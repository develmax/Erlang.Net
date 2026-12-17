using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // All entry seeds must be cons cells with heads different from [].
        // Wrapping the current list in a singleton preserves both invariants:
        // its new head is the old cons. Only then is is_list(hd(L)) equivalent
        // to the nonempty-list test.
        private bool TryEmitNonNilHeadRetry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                { Patterns: var inputs, Guard: { } guard, Body: Expr.Call forward },
                { Patterns: var others, Guard: null, Body: Expr.Call retry }]
                || forward.Arguments.Count != function.Arity || retry.Arguments.Count != function.Arity
                || !TryResolveOrdinaryCallTarget(forward, out var module)
                || !HasOrdinaryClosedTryTarget(retry) || retry.Function != function.Name
                || !IndependentVariables(others))
            {
                return false;
            }

            int column = -1;
            var bindings = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < function.Arity; i++)
            {
                if (forward.Arguments[i] is not Expr.Variable sent || others[i] is not Erlang.Pattern.Variable original
                    || IsWildcard(original))
                {
                    return false;
                }
                if (inputs[i] is Erlang.Pattern.Variable parameter)
                {
                    if (IsWildcard(parameter) || !bindings.Add(parameter.Name) || sent.Name != parameter.Name
                        || retry.Arguments[i] is not Expr.Variable same || same.Name != original.Name)
                    {
                        return false;
                    }
                    continue;
                }

                if (column >= 0 || inputs[i] is not AliasPattern alias
                    || !TryReadPatternAlias(alias, out var list, out var shape)
                    || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } unused }
                    || !IsEffectWildcard(unused) || !DistinctBindings(head, list)
                    || !bindings.Add(head.Name) || !bindings.Add(list.Name) || sent.Name != list.Name
                    || !IsUnaryBif(guard, AutoImportNames.IsList, head)
                    || retry.Arguments[i] is not Expr.List { Items: [Expr.Variable wrapped], Tail: null }
                    || wrapped.Name != original.Name)
                {
                    return false;
                }

                column = i;
            }

            bool seed = false;
            if (column < 0 || !HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (ReferenceEquals(retry, call))
                    {
                        return true;
                    }
                    if (!TryFoldSourceConstant(call.Arguments[column], out var value) || value is not Cons { Head: not Nil } cell)
                    {
                        return false;
                    }

                    seed |= cell.Head is not Cons;

                    return true;
                }
            ) || !seed)
            {
                return false;
            }

            int wrap = Label();
            owner.Op(GetHead, XRegisterTag, column);
            owner.Operand(XRegisterTag, function.Arity);
            owner.EmitNonemptyList(function.Arity, wrap);
            EmitPreparedTail(forward with
            {
                Module = module
            }, location);
            Mark(wrap);
            EmitOwnedRecordHeap(ConsHeapWords, function.Arity);
            EmitFormatCons(
                XRegisterTag,
                column,
                null,
                0,
                column
            );
            EmitPreparedTail(retry, location);

            return true;
        }

        // The catch needs a frame only after every discriminator succeeded.
        // Do not overwrite the original selector on any failing comparison.
        private bool TryEmitCaughtTaggedEntry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, .., Erlang.Pattern.Variable selected] and var fields
                    },
                        Erlang.Pattern.Variable context], Body: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable variable, Expr.Variable retained, var seed]
                            } call
                        }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable original, var unused], Body: var other }]
                || !DistinctBindings(selected, context) || variable.Name != selected.Name || retained.Name != context.Name
                || !HasOrdinaryClosedTryTarget(call) || !TryFoldSourceConstant(seed, out var constant)
                || !IsEffectWildcard(unused) || ReadNestedTagResult(other, original) is not { } fallback
                || fields.Skip(1).SkipLast(1).Any(field => field is not Erlang.Pattern.Literal))
            {
                return false;
            }

            int rejected = Label();
            int handler = Label();
            EmitDetailRecordTest(
                0,
                fields.Count,
                tag,
                rejected
            );
            for (int i = 1; i < fields.Count - 1; i++)
            {
                owner.EmitTuplePart(0, i, function.Arity);
                EmitColumnComparison(function.Arity, ((Erlang.Pattern.Literal)fields[i]).Value, rejected);
            }
            owner.EmitTuplePart(0, fields.Count - 1, 0);
            EmitFrameAllocation(function.Arity, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(constant, function.Arity);
            EmitBranchCall(call, location);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(rejected);
            EmitNestedTagResult(fallback, 0);

            return true;
        }

        // Save the projection once when a failed head test reuses it. On
        // success the tail has sole use as the next call's first argument.
        private bool TryEmitProjectedSpineRetry(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [var shape, Erlang.Pattern.Variable context],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source] } inspect,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List
                                {
                                    Items: [Erlang.Pattern.Literal key],
                                    Tail: Erlang.Pattern.Variable rest
                                }], Body: Expr.Call
                                {
                                    Arguments: [
                                    Expr.Call convert, Expr.Variable firstRecord, Expr.Variable firstContext]
                                } accepted
                            },
                            {
                                Guard: null, Patterns: [var ignored], Body: Expr.Call
                                {
                                    Arguments: [
                                Expr.Variable field, Expr.Variable secondRecord, Expr.Variable secondContext]
                                } rejected
                            }]
                        }
                    }]
                || ReadEventRecord(shape) is not { Alias: { } record, Fields.Count: 1 } entry
                || !entry.Fields.TryGetValue(source.Name, out int index) || !IsEffectWildcard(ignored)
                || !DistinctBindings(record, context, rest) || source.Name == context.Name || rest.Name == source.Name
                || !MatchesVariables(convert.Arguments, rest) || field.Name != source.Name
                || firstRecord.Name != record.Name || secondRecord.Name != record.Name
                || firstContext.Name != context.Name || secondContext.Name != context.Name
                || !TryResolveOrdinaryCallTarget(inspect, out var query)
                || !TryResolveOrdinaryCallTarget(convert, out var mapper)
                || !HasOrdinaryClosedTryTarget(accepted) || !HasOrdinaryClosedTryTarget(rejected))
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                0,
                entry.Tag.Name,
                entry.Count
            ))
            {
                EmitDetailRecordTest(
                    0,
                    entry.Count,
                    entry.Tag,
                    failure
                );
            }

            int other = Label();
            EmitFrameAllocation(function.Arity, 3);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(inspect with
            {
                Module = query
            }, location);
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitColumnComparison(1, key.Value, other);
            EmitRangeTrim(1, 2);
            var converted = EmitBranchCall(convert with
            {
                Module = mapper
            }, at);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitProtectedProjectionTail(accepted, 2, converted);
            Mark(other);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(rejected, 3, at);

            return true;
        }
    }
}
