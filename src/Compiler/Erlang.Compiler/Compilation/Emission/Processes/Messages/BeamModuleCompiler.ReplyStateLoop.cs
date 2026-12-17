using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitReplyStateLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable mode],
                        Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Variable sender, Erlang.Pattern.Variable correlation, Erlang.Pattern.Variable payload]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple
                                        {
                                            Items: [var marker, Erlang.Pattern.Variable reply,
                                    Erlang.Pattern.Variable next]
                                        }, Value: Expr.Call execute
                                    } match,
                                Expr.Call respond, Expr.Call advance]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable destination, Erlang.Pattern.Literal select] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call transform },
                                Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable peer, Right: Expr.Tuple
                                        {
                                            Items: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self,
                                        Expr.Tuple { Items: [Expr.Variable key, Expr.Variable value] }]
                                        }
                                    } send, Expr.Call again]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal ownerKey, Erlang.Pattern.Literal setting] }],
                                Body: Expr.Call { Arguments: [Expr.Variable keep, Expr.Literal updated] } change
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Call skip }]
                        }
                    }]
                || !DistinctBindings(
                    state,
                    mode,
                    sender,
                    correlation,
                    payload,
                    reply,
                    next
                )
                || !IndependentVariables(
                    [marker],
                    state,
                    mode,
                    sender,
                    correlation,
                    payload,
                    reply,
                    next
                )
                || !DistinctBindings(
                    state,
                    mode,
                    destination,
                    converted
                ) || !IndependentVariables([ignored], state, mode)
                || !MatchesVariables(execute.Arguments, payload, state) || !MatchesVariables(
                    respond.Arguments,
                    sender,
                    correlation,
                    reply
                )
                || !MatchesVariables(advance.Arguments, next, mode) || !MatchesVariables(transform.Arguments, state)
                || !owner.ResolvesErlangBif(self) || peer.Name != destination.Name || key.Name != mode.Name || value.Name != converted.Name
                || keep.Name != state.Name || !MatchesVariables(again.Arguments, state, mode) || !MatchesVariables(skip.Arguments, state, mode)
                || !new[] { execute, respond, advance, again, change, skip }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryResolveOrdinaryCallTarget(transform, out _) && !(transform.Function == AutoImportNames.IolistToBinary
                    && owner.ResolvesErlangBif(transform)))
                return false;

            bool tuple = ReturnsRelayedTuple(execute);
            int scan = Label();
            int request = Label();
            int pair = Label();
            int update = Label();
            int other = Label();
            int wait = Label();
            int bad = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(other, [(2, pair), (4, request)]);
            Mark(request);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, tag.Name, other);
            SaveOutgoingX(0, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, 3, 0);
            ReloadOutgoingY(2, 1);
            ClearDetailSlots(2);
            var at = EmitBranchCall(execute, location);
            if (!tuple)
                EmitProjectionTest(IsTuple, 0, bad);

            owner.Op(TestArity, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 1, 2);
            SaveRequestField(0, 2, 2);
            EmitSavedRecordField(0, 1, 0);
            EmitSavedRecordField(0, 2, 1);
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(respond, at);
            Repeat(advance, 2, at);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            Check(0, select.Value, update);
            SaveOutgoingX(1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(transform, location);
            EmitOwnedRecordHeap(6, 1);
            EmitReceiverSelf(1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitTagMatchTuple(1, (XRegisterTag, 1), (XRegisterTag, 0));
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            Repeat(again, 2, at);
            Mark(update);
            Check(1, ownerKey.Value, other);
            Check(0, setting.Value, other);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(updated.Value, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(change, 3, location);
            Mark(other);
            owner.instructions.WriteByte(RemoveMessage);
            Repeat(skip, 3, location);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            EmitBinaryDetailBadMatch(bad, match, execute);

            return true;

            void Repeat(Expr.Call tail, int slots, BeamSourceLocation from)
            {
                ReloadOutgoingY(slots - 2, 1);
                ReloadOutgoingY(slots - 1, 0);
                EmitProtectedProjectionTail(tail, slots, from);
            }

            void Check(int register, Term expected, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(expected);
            }
        }
    }
}
