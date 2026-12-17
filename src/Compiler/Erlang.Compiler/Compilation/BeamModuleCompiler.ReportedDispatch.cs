using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsMailboxCall(Expr.Call call) =>
            TryResolveOrdinaryCallTarget(call, out _, allowControlTransfer: true)
            || owner.ResolvesErlangBif(call) && (call.Function, call.Arguments.Count) is
                (AutoImportNames.ProcessFlag or AutoImportNames.MonitorNode or AutoImportNames.OpenPort, 2)
                or (AutoImportNames.Unlink or AutoImportNames.Unregister, 1);

        private sealed record ReportedExit(
            Expr.Call Log,
            Term Format,
            Expr.Call Source,
            Expr.Call Finish
        );

        private ReportedExit? ReadReportedExit(Expr expression, string? variable, Atom? fixedArgument)
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                        Expr.Call
                    {
                        Arguments: [var format, Expr.List { Items: [Expr.Call source, ..] items, Tail: null }]
                    } log,
                        Expr.Call { Arguments: [var argument] } finish]
                }
                || !TryFoldSourceConstant(format, out var constant)
                || !TryResolveOrdinaryCallTarget(log, out _) || !IsMailboxCall(finish)
                || !IsZeroGuardBif(source) || !owner.ResolvesErlangBif(source))
            {
                return null;
            }

            bool valid = variable is null
                ? items.Count == 1 && argument is Expr.Literal literal && literal.Value.Equals(fixedArgument)
                : items is [_, Expr.Variable boxed] && boxed.Name == variable
                    && argument is Expr.Variable used && used.Name == variable;

            return valid ? new(
                log,
                constant,
                source,
                finish
            ) : null;
        }

        private void EmitReportedExit(ReportedExit plan, Atom? fixedArgument)
        {
            int slots = fixedArgument is null ? 1 : 0;
            EmitFrameAllocation(slots, slots, (slots + 1) * ConsHeapWords);
            if (slots != 0)
            {
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    0
                );
            }

            EmitZeroGuardBif(plan.Source.Function, 0);
            if (slots != 0)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), slots != 0 ? 1 : null, 1);
            owner.EmitConstant(plan.Format, 0);
            var previous = EmitBranchCall(plan.Log, location);
            if (fixedArgument is not null)
            {
                owner.EmitConstant(fixedArgument, 0);
            }
            else
            {
                ReloadOutgoingY(0, 0);
            }
            EmitBranchTail(plan.Finish, slots, previous);
        }

        private bool TryEmitReportedDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable detail]
                    }],
                    Body: var report
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var missing },
                {
                    Patterns: [Erlang.Pattern.Variable input],
                    Guard: Expr.Call { Function: AutoImportNames.IsPid, Arguments: [Expr.Variable checkedInput] } guard,
                    Body: Expr.Call tail
                }]
                || IsWildcard(detail) || IsWildcard(input) || checkedInput.Name != input.Name || !owner.ResolvesErlangBif(guard)
                || !MatchesVariables(tail.Arguments, input) || !HasOrdinaryClosedTryTarget(tail)
                || ReadReportedExit(report, detail.Name, null) is not { } first
                || ReadReportedExit(missing, null, absent) is not { } second)
            {
                return false;
            }

            int scalar = Label();
            int fallback = Label();
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                fallback,
                TupleTypeBits
            );
            EmitReportedExit(first, null);
            Mark(scalar);
            owner.EmitAtomTest(0, absent.Name, fallback);
            EmitReportedExit(second, absent);
            Mark(fallback);
            owner.Op(IsPid, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 1, entries[(tail.Function, 1)]), 1, null);

            return true;
        }

        private bool TryEmitAddressedProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable kept, Erlang.Pattern.Variable address],
                    Body: Expr.Sequence
                    {
                        Items: [
                    ..,
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send,
                            Left: Expr.Tuple { Items: [Expr.Variable name, Expr.Variable key] },
                            Right: Expr.Tuple { Items: [Expr.Call produce, var payload] }
                        } send,
                    Expr.Call tail] items
                    }
                }] || !DistinctBindings(kept, address) || name.Name != address.Name || key.Name != kept.Name
                || !IsZeroGuardBif(produce) || !owner.ResolvesErlangBif(produce)
                || !TryFoldSourceConstant(payload, out var literal)
                || !HasOrdinaryClosedTryTarget(tail) || !MatchesVariables(tail.Arguments, kept))
            {
                return false;
            }

            var actions = new List<EntryCall>();
            foreach (var item in items.SkipLast(2))
            {
                if (item is Expr.Literal)
                {
                    continue;
                }
                if (item is not Expr.Call action || !IsMailboxCall(action))
                {
                    return false;
                }

                var saved = new List<(int Destination, int Source)>();
                var constants = new List<(int Destination, Term Value)>();
                for (int i = 0; i < action.Arguments.Count; i++)
                {
                    if (action.Arguments[i] is Expr.Variable input && (input.Name == kept.Name || input.Name == address.Name))
                    {
                        saved.Add((i, input.Name == kept.Name ? 1 : 0));
                    }
                    else if (TryFoldSourceConstant(action.Arguments[i], out var constant))
                    {
                        constants.Add((i, constant));
                    }
                    else
                    {
                        return false;
                    }
                }
                actions.Add(new(
                    action,
                    action.Module,
                    [],
                    constants,
                    saved
                ));
            }
            if (actions.Count == 0)
            {
                return false;
            }

            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            var at = location;
            foreach (var action in actions)
            {
                owner.EmitOrderedTailMoves(action.Moves, action.Constants, action.SavedInputs);
                at = EmitBranchCall(action.Call, at);
            }

            EmitOwnedRecordHeap(6, 0);
            EmitZeroGuardBif(produce.Function, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(literal);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 1);
            EmitMailboxSend(send, at);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 1, entries[(tail.Function, 1)]), 1, 1);

            return true;
        }
    }
}
