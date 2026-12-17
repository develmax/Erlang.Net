using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A send clobbers the X registers. If the continuation reads
        // one incoming binding, stage just that binding before building
        // the message. This frees its register for self/0.
        private bool TryEmitRetainedArgumentSend(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable retained, Erlang.Pattern.Variable other],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable target } send,
                        Expr.Call tail
                    ]
                    }
                } clause
            ]
                || !DistinctBindings(retained, other) || target.Name != retained.Name && target.Name != other.Name
                || ReadEntryCall(tail, [], [retained.Name]) is not { SavedInputs.Count: > 0 } continuation
                || ReadCallArgumentConstructions(
                    [send.Left, send.Right],
                    result: -1,
                    saved: new Dictionary<string, int> { [retained.Name] = 0 },
                    inputs: new Dictionary<string, int> { [other.Name] = 1 },
                    isSelf: IsReceiverSelf
                ) is not { Live: 2 } message)
            {
                return false;
            }

            if (clause.Guard is not null)
            {
                if (ReadEntryTypeGuard(clause, clause.Guard) is not { } guard)
                {
                    return false;
                }

                EmitProjectionTest(guard.Opcode, guard.Register, failure);
            }

            EmitFrameAllocation(message.Live, 1, message.Constructions.Sum(item => item.HeapWords));
            SaveOutgoingX(0, 0);
            EmitCallArgumentConstructions(message, -1, heapChecked: true);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitOrderedTailMoves(continuation.Moves, continuation.Constants, continuation.SavedInputs);
            EmitPreparedFrameTail(continuation, at, 1);

            return true;
        }
    }
}
