using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairedListSuccess(
            Atom Tag,
            Expr.Call Build,
            Term Left,
            Term Right,
            Expr.Call? Map,
            Expr.Call? Continue,
            Term? Seed
        );

        private PairedListSuccess? ReadPairedListSuccess(
            Clause row,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable? input,
            HashSet<string> names
        )
        {
            if (row.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable result] }]
                || names.Contains(result.Name) || IsWildcard(result))
            {
                return null;
            }

            Expr.Call? mapper = null;
            Expr.Call? continuation = null;
            Term? seed = null;
            Expr start;
            if (input is null)
            {
                start = row.Body;
            }
            else if (row.Body is Expr.Sequence
            {
                Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable built, Value: var init },
                        Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call map },
                        Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c, var last] } tail
                    ]
            }
                && !names.Contains(built.Name) && !names.Contains(changed.Name) && DistinctBindings(result, built, changed)
                && MatchesVariables(map.Arguments, [input]) && HasOrdinaryClosedTryTarget(map)
                && a.Name == built.Name && b.Name == changed.Name && c.Name == context.Name
                && TryFoldSourceConstant(last, out var value) && HasOrdinaryClosedTryTarget(tail))
            {
                start = init;
                mapper = map;
                continuation = tail;
                seed = value;
            }
            else
            {
                return null;
            }

            if (start is not Expr.Call { Arguments: [Expr.Variable data, Expr.Variable options, var x, var y] } project
                || data.Name != result.Name || options.Name != context.Name || !HasOrdinaryClosedTryTarget(project)
                || !TryFoldSourceConstant(x, out var left) || !TryFoldSourceConstant(y, out var right))
            {
                return null;
            }

            return new(
                tag,
                project,
                left,
                right,
                mapper,
                continuation,
                seed
            );
        }

        private sealed record PairedListFallback(
            Atom Tag,
            Atom Reason,
            Expr.Call? Make,
            Term? Argument,
            Expr.Call? Map
        );

        private PairedListFallback? ReadPairedListFallback(
            Clause row,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable? input,
            HashSet<string> names
        )
        {
            if (row.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [
                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal { Value: Atom reason }]
                }])
            {
                return null;
            }

            if (input is not null)
            {
                return Pair(row.Body, input) ? new(
                    tag,
                    reason,
                    null,
                    null,
                    null
                ) : null;
            }

            if (row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable value,
                        Value: Expr.Call { Arguments: [Expr.Call { Arguments: [var key] } create] } map
                    },
                        var result
                    ]
                }
                || !Pair(result, value) || IsWildcard(value) || names.Contains(value.Name)
                || !TryFoldSourceConstant(key, out var argument) || !BindActionCall(ref create) || !HasOrdinaryClosedTryTarget(map))
            {
                return null;
            }

            return new(
                tag,
                reason,
                create,
                argument,
                map
            );

            bool Pair(Expr expression, Erlang.Pattern.Variable source) =>
                expression is Expr.List { Tail: null, Items: [Expr.Tuple { Items: var fields }] }
                && MatchesVariables(fields, [source, context]);
        }

        private void EmitPairedListSuccess(PairedListSuccess plan, bool retained)
        {
            if (retained)
            {
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(plan.Right, 3);
                owner.MoveToX0(XRegisterTag, 2);
                owner.EmitConstant(plan.Left, 2);
            }
            else
            {
                if (plan.Map is not null)
                {
                    EmitFrameAllocation(5, 2);
                    SaveOutgoingX(2, 0);
                    SaveOutgoingX(1, 1);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(plan.Left, 2);
                owner.EmitConstant(plan.Right, 3);
                owner.MoveToX0(XRegisterTag, 4);
            }

            if (plan.Map is null)
            {
                if (retained)
                {
                    EmitProtectedProjectionTail(plan.Build, 1, owner.lastEmittedLine);
                }
                else
                {
                    EmitPreparedTail(plan.Build, owner.lastEmittedLine);
                }

                return;
            }

            var at = EmitBranchCall(plan.Build, owner.lastEmittedLine);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(plan.Map, at);
            ReloadOutgoingY(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.Seed!, 3);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(plan.Continue!, 2, at);
        }

        private void EmitPairedListFallback(PairedListFallback plan, bool retained)
        {
            int live = retained ? 0 : 3;
            int frame = retained ? 2 : 0;
            int tag = retained ? YRegisterTag : XRegisterTag;
            int first = 1;
            int second = retained ? 0 : 2;
            if (plan.Make is { } create)
            {
                if (!retained)
                {
                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(2, 0);
                }

                owner.EmitConstant(plan.Argument!, 0);
                var at = EmitBranchCall(create, owner.lastEmittedLine);
                EmitBranchCall(plan.Map!, at);
                live = frame = 1;
                first = second = 0;
            }

            EmitOwnedRecordHeap(3 + ConsHeapWords, live);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(plan.Make is null ? tag : XRegisterTag, first);
            owner.Operand(plan.Make is null ? tag : YRegisterTag, second);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            if (frame != 0)
            {
                owner.EmitFrameReturn(frame);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        // Build both alternatives from the same product projection. Without
        // the closed list-or-sentinel proof a third input might hit case_end.
        private bool TryEmitPairedListChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (2 or 3)
                || function.Clauses is not [{ Guard: null, Body: Expr.Case decision } row]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, inputs))
            {
                return false;
            }

            var context = inputs[^1];
            Expr.Call? acquire = null;
            Term? argument = null;
            Atom? sentinel = null;
            PairedListSuccess? early = null;
            PairedListFallback? retained = null;
            PairedListSuccess? success;
            PairedListFallback? missing;
            if (decision.Value is Expr.Call { Arguments: [var option] } read
                && decision.Clauses is [{ Guard: null } first, { Guard: null } second, _] && BindActionCall(ref read))
            {
                var data = inputs.Length == 3 ? inputs[0] : null;
                if (option is Expr.Variable source && source.Name == inputs[^2].Name)
                {
                    if (data is not null)
                    {
                        if (!HasOnlyLocalCalls(
                            function,
                            inputs.Length,
                            (_, call) =>
                            {
                                if (ReadLocalSingletonArgument(call.Arguments[1]) is not { } known
                                    || argument is not null && !known.Equals(argument))
                                {
                                    return false;
                                }

                                argument = known;

                                return true;
                            }
                        ) || argument is null)
                        {
                            return false;
                        }
                    }
                }
                else if (!TryFoldSourceConstant(option, out argument))
                {
                    return false;
                }

                acquire = read;
                success = ReadPairedListSuccess(
                    first,
                    context,
                    data,
                    names
                );
                missing = ReadPairedListFallback(
                    second,
                    context,
                    data,
                    names
                );
            }
            else if (inputs.Length == 3 && decision.Value is Expr.Variable value && value.Name == inputs[0].Name
                && decision.Clauses is [{ Guard: { } guardA } a, { Guard: { } guardB } b, { Guard: { } guardC } c, { Guard: { } guardD } d, _]
                && guardA is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable subject,
                    Right: Expr.Literal { Value: Atom marker }
                } && subject.Name == inputs[1].Name
                && guardC is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable same,
                    Right: Expr.Literal { Value: Atom test }
                } && same.Name == inputs[1].Name && marker.Equals(test)
                && IsDirectStateBif(guardB, AutoImportNames.IsList, inputs[1].Name)
                && IsDirectStateBif(guardD, AutoImportNames.IsList, inputs[1].Name)
                && HasProperForwardedColumn(function, 1, marker))
            {
                sentinel = marker;
                early = ReadPairedListSuccess(
                    a,
                    context,
                    null,
                    names
                );
                success = ReadPairedListSuccess(
                    b,
                    context,
                    inputs[1],
                    names
                );
                missing = ReadPairedListFallback(
                    c,
                    context,
                    null,
                    names
                );
                retained = ReadPairedListFallback(
                    d,
                    context,
                    inputs[1],
                    names
                );
                if (early is null || !early.Tag.Equals(success?.Tag) || retained is null || !retained.Tag.Equals(missing?.Tag)
                    || !retained.Reason.Equals(missing?.Reason))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            if (success is null || missing is null || success.Tag.Equals(missing.Tag)
                || decision.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom failureTag }, Erlang.Pattern.Variable reason]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [var format, Expr.List { Items: [Expr.Variable payload], Tail: null }] } report, var final]
                    }
                }
                || !missing.Tag.Equals(failureTag) || !BindOnce(names, reason) || payload.Name != reason.Name
                || !TryFoldSourceConstant(format, out var message) || !TryFoldSourceConstant(final, out var result)
                || !BindActionCall(ref report))
            {
                return false;
            }

            int accepted = Label();
            int mapped = early is null ? 0 : Label();
            int rejected = Label();
            int original = retained is null ? 0 : Label();
            int error = Label();
            int invalid = Label();
            int field = acquire is null ? 4 : 2;
            int frame = function.Arity - 1;
            if (acquire is not null)
            {
                EmitFrameAllocation(function.Arity, frame);
                SaveOutgoingX(frame, 0);
                if (frame == 2)
                {
                    SaveOutgoingX(0, 1);
                }
                if (argument is not null)
                {
                    owner.EmitConstant(argument, 0);
                }

                EmitBranchCall(acquire, location);
            }

            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, field - 1);
            owner.EmitTuplePart(0, 1, field);
            EmitTagPair(
                field - 1,
                success.Tag,
                accepted,
                missing.Tag,
                rejected,
                invalid
            );
            Mark(accepted);
            if (early is not null)
            {
                owner.EmitAtomTest(
                    1,
                    sentinel!.Name,
                    mapped,
                    AtomTypeBits | ProperListTypeBits
                );
                EmitPairedListSuccess(early, false);
                Mark(mapped);
            }

            EmitPairedListSuccess(success, acquire is not null);
            Mark(rejected);
            owner.EmitAtomTest(field, missing.Reason.Name, error);
            if (retained is not null)
            {
                owner.EmitAtomTest(
                    1,
                    sentinel!.Name,
                    original,
                    AtomTypeBits | ProperListTypeBits
                );
            }

            EmitPairedListFallback(missing, acquire is not null);
            if (retained is not null)
            {
                Mark(original);
                EmitPairedListFallback(retained, false);
            }

            Mark(error);
            if (acquire is null)
            {
                EmitFrameAllocation(field + 1, 0, ConsHeapWords);
            }
            else
            {
                EmitOwnedRecordHeap(ConsHeapWords, field + 1);
            }
            EmitWindowSingleton(XRegisterTag, field, 1);
            if (acquire is not null)
            {
                EmitRangeTrim(frame, 0);
            }

            owner.EmitConstant(message, 0);
            EmitBranchCall(report, owner.lastEmittedLine);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }
    }
}
