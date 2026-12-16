using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitReversedCaptureMap(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasNilTerminatedMapperResult || function.HasProvenRecursiveTupleInput
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator { Strict: false }] }
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable inner, Erlang.Pattern.Variable outer
                    ],
                    Body: Expr.List
                    {
                        Items: [Expr.Call transform],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }
                || recur.Function != function.Name || !MatchesVariables(
                    recur.Arguments,
                    tail,
                    inner,
                    outer
                )
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(transform, out string? module))
            {
                return false;
            }

            var fields = head switch
            {
                Erlang.Pattern.Variable item => new[] { item },
                Erlang.Pattern.Tuple tuple when tuple.Items.Count >= 2
                    && tuple.Items.All(field => field is Erlang.Pattern.Variable) => tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray(),
                _ => []
            };
            bool itemFirst = head is Erlang.Pattern.Variable element && MatchesVariables(
                transform.Arguments,
                element,
                outer,
                inner
            );
            if (fields.Length == 0 || fields.Length + 2 >= FirstReservedXRegister
                || !DistinctBindings([tail, inner, outer, .. fields])
                || !itemFirst && !MatchesVariables(transform.Arguments, [outer, inner, .. fields]))
            {
                return false;
            }

            // Save both captures before projecting fields or permuting X1 and X2.
            // Preserve X0 on a skipped row.
            int width = function.Arity;
            int skip = fields.Length > 1 ? Label() : 0;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            if (skip != 0)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    width,
                    XRegisterTag,
                    0
                );
                EmitTupleArityGuard(width, fields.Length, skip);
                EmitFrameAllocation(width + 1, width);
                SaveOutgoingX(0, 0);
            }
            else
            {
                EmitFrameAllocation(width, width);
            }

            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            if (skip != 0)
            {
                // Reserve a temporary above the entire destination range if
                // projecting more than two fields into X2 and upwards.
                int source = width;
                if (fields.Length > 2)
                {
                    source = fields.Length + 1;
                    owner.MoveRegister(
                        XRegisterTag,
                        width,
                        XRegisterTag,
                        source
                    );
                }

                for (int i = 0; i < fields.Length; i++)
                {
                    owner.EmitTuplePart(source, i, i + 2);
                }
            }
            else
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    itemFirst ? 0 : 2,
                    YRegisterTag,
                    0
                );
            }

            if (itemFirst)
            {
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
            }
            else
            {
                ReloadOutgoingY(1, 0);
            }
            var at = EmitBranchCall(transform with { Module = module }, location);
            ReloadOutgoingY(0, width);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, width);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, width);
            if (skip != 0)
            {
                Mark(skip);
                EmitRecursiveListMappingRejection(function, entry, width);
            }

            if (itemFirst && function.Clauses[^1].Body is Expr.Call invalid && CallLocation(invalid, location) == location)
            {
                owner.EmitMappingEnd(done, Label());
            }
            else
            {
                EmitRecursiveListMappingEnd(function, done);
            }

            return true;
        }

        private bool TryEmitRetiredMapInput(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable initial,
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [var seed, Expr.Variable keep]
                            } collect
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var convert }, Expr.Call target]
                    }
                } clause] || clause.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var args = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. args, initial, result]) || keep.Name != args[0].Name
                || !localFunctions.TryGetValue((collect.Function, 2), out var helper) || !helper.IsRecursiveListMapper
                || !entries.ContainsKey((collect.Function, 2))
                || ReadProjectionChain(seed, keep.Name) is not { } start
                || ReadProjectionChain(convert, initial.Name) is not { } following
                || !MatchesVariables(target.Arguments, [result, .. args.Skip(1)])
                || !TryResolveOrdinaryCallTarget(target, out var module))
            {
                return false;
            }

            int width = args.Length;
            EmitBranchFrame(width, 0);
            var at = EmitProjectionChain(start);
            ReloadOutgoingY(width - 1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                width - 1
            );
            EmitRangeTrim(1, width - 1);
            at = EmitBranchCall(collect, at);
            at = EmitProjectionChain(following, at);
            // The last argument was moved to the oldest surviving slot.
            ReloadOutgoingY(width - 2, width - 1);
            for (int i = width - 2; i >= 1; i--)
            {
                ReloadOutgoingY(width - 2 - i, i);
            }

            EmitPreparedFrameTail(new EntryCall(
                target,
                module,
                [],
                []
            ), at, width - 1);

            return true;
        }
    }
}
