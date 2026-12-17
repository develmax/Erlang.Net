using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // SSA can reuse the whole cons when both list operands are the same
        // bindings projected from it. Keep the owning term live across calls.
        private static bool RebuildsListCell(Expr value, Erlang.Pattern.Variable head, Erlang.Pattern.Variable tail) =>
            value is Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable rest }
            && item.Name == head.Name && rest.Name == tail.Name;

        private sealed record CheckedListCell(
            Erlang.Pattern.Variable Head,
            Erlang.Pattern.Variable Tail,
            Expr.Call Probe,
            Expr Accepted,
            Expr Rejected
        );

        private CheckedListCell? ReadCheckedListCell(Pattern cell, Expr body)
        {
            if (cell is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                || !DistinctBindings(head, tail)
                || body is not Expr.Case { Value: Expr.Call probe } choice
                || !MatchesVariables(probe.Arguments, head) || !HasOrdinaryClosedTryTarget(probe)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || !HasExhaustiveLiteralResults(probe, [Term.A(ErlangBooleanAtoms.True), Term.A(ErlangBooleanAtoms.False)]))
            {
                return null;
            }

            return new(
                head,
                tail,
                probe,
                yes,
                no
            );
        }

        private BeamSourceLocation EmitCheckedListCell(
            CheckedListCell cell,
            int headSlot,
            int reject,
            int? projectedX = null
        )
        {
            if (projectedX is int register)
            {
                owner.MoveToX0(XRegisterTag, register);
            }
            else
            {
                ReloadOutgoingY(headSlot, 0);
            }

            var at = EmitBranchCall(cell.Probe, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);

            return at;
        }

        private void EmitRetainedListCons(int headSlot, int restSlot, int argument)
        {
            EmitOwnedRecordHeap(2, 0);
            owner.Op(PutList, YRegisterTag, headSlot);
            owner.Operand(YRegisterTag, restSlot);
            owner.Operand(XRegisterTag, argument);
        }

        private bool TryEmitRetainedListScan(FunctionDefinition function, int failure)
        {
            int arity = function.Arity;
            int input = arity - 1;
            if (!CanEmitClosedTryTuple(function) || arity < 2 || arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null } step,
                { Guard: null, Body: Expr.Call exhausted } end
                ]
                || ReadCheckedListCell(step.Patterns[input], step.Body) is not
                { Accepted: Expr.Call advance, Rejected: Expr.Call done } cell
                || !IsEmptyListPattern(end.Patterns[input])
                || !HasOrdinaryClosedTryTarget(advance) || advance.Function != function.Name || advance.Arguments.Count != arity
                || !HasOrdinaryClosedTryTarget(done) || done.Arguments.Count != arity
                || !HasOrdinaryClosedTryTarget(exhausted) || exhausted.Arguments.Count != arity
                || advance.Arguments[input] is not Expr.Variable next || next.Name != cell.Tail.Name
                || !RebuildsListCell(done.Arguments[input], cell.Head, cell.Tail) || !IsNilExpression(exhausted.Arguments[input]))
            {
                return false;
            }

            int accumulator = -1;
            var names = new HashSet<string>(StringComparer.Ordinal) { cell.Head.Name, cell.Tail.Name };
            var finalNames = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < input; index++)
            {
                if (step.Patterns[index] is not Erlang.Pattern.Variable current || !BindOnce(names, current)
                    || end.Patterns[index] is not Erlang.Pattern.Variable last || !BindOnce(finalNames, last)
                    || done.Arguments[index] is not Expr.Variable returned || returned.Name != current.Name
                    || exhausted.Arguments[index] is not Expr.Variable empty || empty.Name != last.Name)
                {
                    return false;
                }

                if (advance.Arguments[index] is Expr.Variable same && same.Name == current.Name)
                {
                    continue;
                }
                if (accumulator >= 0 || !RebuildsListCell(advance.Arguments[index], cell.Head, current))
                {
                    return false;
                }

                accumulator = index;
            }

            if (accumulator < 0)
            {
                return false;
            }

            int reject = Label();
            int nil = Label();
            int frame = arity + 2;
            owner.EmitNonemptyList(input, nil);
            EmitFrameAllocation(arity, frame);
            for (int index = input; index >= 0; index--)
            {
                SaveOutgoingX(index, frame - 1 - index);
            }
            owner.EmitListParts(
                input,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            var at = EmitCheckedListCell(cell, 1, reject);
            EmitRetainedListCons(1, frame - 1 - accumulator, accumulator);
            ReloadOutgoingY(0, input);
            for (int index = input - 1; index >= 0; index--)
            {
                if (index != accumulator)
                {
                    ReloadOutgoingY(frame - 1 - index, index);
                }
            }
            EmitPreparedFrameTail(new EntryCall(
                advance,
                null,
                [],
                []
            ), at, frame);

            Mark(reject);
            for (int index = input; index >= 0; index--)
            {
                ReloadOutgoingY(frame - 1 - index, index);
            }
            EmitPreparedFrameTail(new EntryCall(
                done,
                null,
                [],
                []
            ), at, frame);

            Mark(nil);
            owner.EmitNilTest(XRegisterTag, input, failure);
            EmitRegisterTailTarget(exhausted, arity);

            return true;
        }
    }
}
