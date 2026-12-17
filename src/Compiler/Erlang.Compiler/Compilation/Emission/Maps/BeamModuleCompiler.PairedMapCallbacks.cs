using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasForwardedTupleAlias(FunctionDefinition function, int input, int width)
        {
            var seen = new HashSet<(string, int, int)>();
            bool seeded = false;

            return Prove(function, input) && seeded;

            bool Prove(FunctionDefinition target, int index)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }
                if (!seen.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, site) =>
                {
                    if (site.Arguments[index] is not Expr.Variable argument
                        || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, site)) is not { } row)
                    {
                        return false;
                    }
                    for (int i = 0; i < row.Patterns.Count; i++)
                    {
                        if (row.Patterns[i] is AliasPattern alias && TryReadPatternAlias(alias, out var variable, out var shape)
                            && variable.Name == argument.Name && shape is Erlang.Pattern.Tuple tuple && tuple.Items.Count == width)
                        {
                            seeded = true;

                            return true;
                        }
                        if (row.Patterns[i] is Erlang.Pattern.Variable name && name.Name == argument.Name)
                        {
                            return Prove(caller, i);
                        }
                    }

                    return false;
                }
                );
            }
        }

        private void EmitUpdateFailureEdge(
            int label,
            Expr.RecordUpdate update,
            int tag,
            int register
        )
        {
            Mark(label);
            if (update.FailureSourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            }

            owner.Op(BadRecord, tag, register);
        }

        private void EmitPreparedDynamic(Expr.Call apply, int arity, BeamSourceLocation previous)
        {
            owner.EmitCallLine(apply, previous);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, arity);
        }

        private bool TryEmitPairedMapApply(FunctionDefinition function, int failure)
        {
            int count = function.Arity;
            if (count < 2 || count + 3 >= FirstReservedXRegister || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern root, ..] parameters,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable module, Value: Expr.Call { Arguments: [Expr.Variable lookup] } source },
                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call left },
                        Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call right },
                        Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: null, Patterns: [var token], Body: Expr.RecordUpdate
                                {
                                    Value: Expr.Variable input, Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable options] } create } field]
                                } update
                            },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call collect }, Expr.Call pass]
                                }
                            }]
                        }]
                    }
                }]
                || !TryReadPatternAlias(root, out var subject, out var pattern) || pattern is not Erlang.Pattern.Tuple outer
                || outer.Items is not [.., AliasPattern nested] || outer.Items.SkipLast(1).Any(item => !IsEffectWildcard(item))
                || !TryReadPatternAlias(nested, out var binding, out var details)
                || details is not MapPattern
                {
                    Fields: [
                    { Key: Expr.Literal { Value: Atom argumentKey }, Value: Erlang.Pattern.Variable arg },
                    { Key: Expr.Literal { Value: Atom lookupKey }, Value: Erlang.Pattern.Variable choose }]
                }
                || lookupKey.Equals(argumentKey) || lookup.Name != choose.Name || options.Name != binding.Name
                || parameters.Skip(1).Any(item => item is not Erlang.Pattern.Variable) || first.Name != selector.Name
                || ReadFixedApply(left) is not
                {
                    Module: Expr.Variable one, Function: Expr.Literal { Value: Atom start },
                    Arguments: [Expr.Variable x]
                } || ReadFixedApply(right) is not
                {
                    Module: Expr.Variable two, Function: Expr.Literal { Value: Atom end }, Arguments: [Expr.Variable y]
                }
                || one.Name != module.Name || two.Name != module.Name || x.Name != arg.Name || y.Name != arg.Name
                || ReadClosedTuplePatternLiteral(token) is not { } expected || !IsEffectWildcard(any)
                || !MatchesVariables(
                    pass.Arguments,
                    second,
                    result,
                    binding
                )
                || !BindActionCall(ref source) || !BindActionCall(ref collect) || !BindActionCall(ref create) || !BindActionCall(ref pass))
            {
                return false;
            }

            Erlang.Pattern.Variable[] args = [subject, .. parameters.Skip(1).Cast<Erlang.Pattern.Variable>()];
            int position = Array.FindIndex(args, item => item.Name == input.Name);
            if (position <= 0 || !DistinctBindings([.. args, binding, arg, choose, module, first, second, result])
                || !MatchesVariables(collect.Arguments, args))
            {
                return false;
            }

            int otherwise = Label();
            int invalid = Label();
            int frame = count + 3;
            int saved = frame - 1 - position;
            EmitTupleArityGuard(0, outer.Items.Count, failure);
            owner.EmitTuplePart(0, outer.Items.Count - 1, count);
            owner.Op(IsMap, LabelTag, failure);
            owner.Operand(XRegisterTag, count);
            EmitKnownMapFields(
                XRegisterTag,
                count,
                failure,
                (argumentKey, XRegisterTag, count + 2),
                (lookupKey, XRegisterTag, count + 1)
            );
            EmitFrameAllocation(frame, frame);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(count + 2, 1);
            SaveOutgoingX(count, 2);
            for (int i = count - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, frame - 1 - i);
            }

            owner.MoveToX0(XRegisterTag, count + 1);
            var at = EmitBranchCall(source, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(start, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedDynamic(left, 1, at);
            at = CallLocation(left, at);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(end, 2);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            EmitPreparedDynamic(right, 1, at);
            at = CallLocation(right, at);
            SaveOutgoingX(0, 0);
            EmitColumnComparison(
                1,
                expected,
                otherwise,
                tag: YRegisterTag
            );
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills(Enumerable.Range(0, frame).Where(index => index != saved).ToArray());
            EmitBranchCall(create, at);
            owner.EmitRecordTest(
                invalid,
                YRegisterTag,
                saved,
                Term.A(update.Name),
                update.Arity
            );
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                saved,
                0,
                [(field.Index, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(frame);

            Mark(otherwise);
            for (int i = count - 1; i >= 0; i--)
            {
                ReloadOutgoingY(frame - 1 - i, i);
            }

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                frame - 2
            );
            EmitRangeTrim(frame - 2, 2);
            at = EmitBranchCall(collect, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(pass, 2, at);
            EmitUpdateFailureEdge(
                invalid,
                update,
                YRegisterTag,
                saved
            );

            return true;
        }

        private void EmitPairedKeyLookup(Expr.Call invoke, Atom name, int? key = null)
        {
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 3), (XRegisterTag, 0));
            if (key is int index)
            {
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, index));
            }

            owner.EmitConstant(name, 3);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedDynamic(invoke, 2, location);
        }

        private bool TryEmitFilteredPairLookup(FunctionDefinition function, int failure)
        {
            if (function.Arity != 4 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [var ignoreX, var ignoreY, MapPattern
                        {
                            Fields: [
                                { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable flag }]
                        }]
                    }, var a, var b, var c],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable check, Right: var expected },
                    Body: var normal
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable map]
                    },
                        Erlang.Pattern.Variable handle, Erlang.Pattern.Variable module, Erlang.Pattern.Variable rest],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call invoke }, Expr.Call pass]
                    }
                }]
                || !IsEffectWildcard(ignoreX) || !IsEffectWildcard(ignoreY) || !IndependentVariables([a, b, c], flag)
                || IsWildcard(flag) || flag.Name != check.Name || !TryFoldSourceConstant(expected, out var literal)
                || !TryFoldSourceConstant(normal, out var constant)
                || !DistinctBindings(
                    first,
                    second,
                    map,
                    handle,
                    module,
                    rest,
                    result
                )
                || ReadFixedApply(invoke) is not
                {
                    Module: Expr.Variable target, Function: Expr.Literal { Value: Atom method },
                    Arguments: [Expr.Variable context, Expr.Tuple tuple]
                }
                || module.Name != target.Name || handle.Name != context.Name || !MatchesVariables(tuple.Items, first, second)
                || !MatchesVariables(
                    pass.Arguments,
                    result,
                    map,
                    rest
                ) || !BindActionCall(ref pass))
            {
                return false;
            }

            if (!HasForwardedTupleAlias(function, 0, 3))
            {
                EmitTupleArityGuard(0, 3, failure);
            }

            int apply = Label();
            owner.EmitTuplePart(0, 2, 4);
            owner.Op(IsMap, LabelTag, apply);
            owner.Operand(XRegisterTag, 4);
            EmitKnownMapFields(
                XRegisterTag,
                4,
                apply,
                (key, XRegisterTag, 5)
            );
            EmitColumnComparison(
                5,
                literal,
                apply,
                ExactNotEqualTest
            );
            owner.EmitLiteralReturn(constant);
            Mark(apply);
            EmitFrameAllocation(5, 2, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            EmitPairedKeyLookup(invoke, method);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            EmitProtectedProjectionTail(pass, 2, CallLocation(invoke, location));

            return true;
        }
    }
}
