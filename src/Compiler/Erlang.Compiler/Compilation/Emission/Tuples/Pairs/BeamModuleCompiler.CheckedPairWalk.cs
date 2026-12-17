using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedPairWalk(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity < 1 || function.Arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Patterns: [.., Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] } pair],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call apply } match,
                            Expr.Call { Module: null, DynamicRemote: false } next]
                    }
                } row,
                { Guard: null, Patterns: [.., var nil], Body: var returned } done]
                || !IsEmptyListPattern(nil) || !IndependentVariables(done.Patterns.SkipLast(1))
                || !TryFoldSourceConstant(returned, out var result)
                || !IndependentVariables(
                    row.Patterns.SkipLast(1),
                    left,
                    right,
                    rest
                )
                || ReadConjunctiveEntryTests(row with
                {
                    Patterns = pair.Items
                }) is not
                    [{ Register: 0 } first, { Register: 1 } second]
                || apply.Arguments.Count < function.Arity + 1 || apply.Arguments.Count >= FirstReservedXRegister
                || !BindActionCall(ref apply) || next.Function != function.Name
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var prefix = row.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. prefix, left, right, rest])
                || !MatchesVariables(next.Arguments, [.. prefix, rest])
                || !MatchesVariables(apply.Arguments.Take(prefix.Length + 2).ToArray(), [.. prefix, left, right])
                || ReadConstantArguments(apply.Arguments.Skip(prefix.Length + 2)) is not { } literals)
            {
                return false;
            }

            int head = function.Arity;
            int empty = Label();
            int rejected = Label();
            EmitProjectList(
                head - 1,
                head,
                head + 1,
                empty
            );
            owner.EmitTupleCheck(head, 2, failure);
            owner.EmitTuplePart(head, 0, head + 2);
            EmitProjectionTest(first.Opcode, head + 2, failure);
            owner.EmitTuplePart(head, 1, head);
            EmitProjectionTest(second.Opcode, head, failure);

            // Neither the tuple nor its tests are live across the call.
            // Keep the tail in Y0 and the invariant arguments above it.
            EmitFrameAllocation(head + 3, head);
            SaveOutgoingX(head + 1, 0);
            for (int i = 1; i < head; i++)
            {
                SaveOutgoingX(head - i - 1, i);
            }

            owner.EmitOrderedTailMoves([(head - 1, head + 2)],
                literals.Select((value, i) => (head + 1 + i, value)).ToList());
            var at = EmitBranchCall(apply, location);
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            for (int i = 0; i < head; i++)
            {
                ReloadOutgoingY(i, head - 1 - i);
            }

            EmitTailLocal(owner.LocalCallTarget(function.Name, head, entry), head, head);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, head - 1, failure);
            owner.EmitLiteralReturn(result);
            EmitTaggedCallMatchFailure(
                match,
                rejected,
                at,
                at
            );

            return true;
        }
    }
}
