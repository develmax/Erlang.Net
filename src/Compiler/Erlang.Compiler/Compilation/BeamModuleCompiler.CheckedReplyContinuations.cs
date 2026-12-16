using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedReplyContinuations(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row))
            {
                return false;
            }

            return TryProjectedModuleContinuation(row) || TryCheckedMessageReply(row);
        }

        // The projection still owns X0 at the end of the checked success block.
        // Start the dynamic apply's parallel copy only after extracting it.
        private bool TryProjectedModuleContinuation(Clause row)
        {
            if (row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Call read } match,
                        Expr.Call { DynamicRemote: true } apply]
                }
                || ReadFixedApply(apply) is not (Expr.Variable module, Expr.Literal { Value: Atom method }, var arguments)
                || arguments.Count < 1 || arguments.Count + 1 != row.Patterns.Count
                || arguments.Count + 2 > FirstReservedXRegister || read.Arguments.Count > FirstReservedXRegister)
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            string[] names = parameters.Select(p => p.Name).ToArray();
            var fields = tuple.Items.OfType<Erlang.Pattern.Variable>().Where(p => !IsWildcard(p)).ToArray();
            if (!IndependentVariables(tuple.Items) || fields is not [var field]
                || module.Name != field.Name || !DistinctBindings([.. parameters, field])
                || !MatchesVariables(arguments, parameters[..^1])
                || !read.Arguments.OfType<Expr.Variable>().Any(v => v.Name == names[^1])
                || ReadEntryCall(read, names) is not { } entry)
            {
                return false;
            }

            int width = arguments.Count;
            int failure = Label();
            EmitFrameAllocation(names.Length, width);
            for (int slot = 0; slot < width; slot++)
            {
                SaveOutgoingX(width - 1 - slot, slot);
            }

            EmitEntryCall(entry);
            owner.EmitTupleCheck(0, tuple.Items.Count, failure);
            owner.EmitTuplePart(0, Array.IndexOf(tuple.Items.ToArray(), field), 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                width
            );
            owner.EmitOrderedTailMoves([], [(width + 1, method)],
                Enumerable.Range(0, width).Select(i => (i, width - 1 - i)).ToList());
            owner.EmitCallLine(apply, CallLocation(read, location));
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, width);
            owner.Operand(BeamWire.UnsignedTag, width);
            EmitColumnMatchFailure(
                failure,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryCheckedMessageReply(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable key, Erlang.Pattern.Variable context]
                || row.Body is not Expr.Receive
                {
                    Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom request }, Erlang.Pattern.Variable compared, Erlang.Pattern.Variable peer]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom accepted }, Value: Expr.Call effect } match,
                                Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                    Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.Variable returned] }
                                } send,
                                Expr.Literal result]
                            }
                        }]
                } || !DistinctBindings(key, context, peer)
                || key.Name != compared.Name || target.Name != peer.Name || returned.Name != key.Name
                || !MatchesVariables(
                    effect.Arguments,
                    key,
                    peer,
                    context
                ) || !BindActionCall(ref effect))
            {
                return false;
            }

            int scan = Label();
            int skip = Label();
            int wait = Label();
            int failure = Label();
            EmitBranchFrame(2, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                request,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitSavedKeyComparison(skip, 2);
            owner.instructions.WriteByte(RemoveMessage);
            SaveReplyField(2, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);

            // The context has its last use in the effect call. Both peer and
            // correlation key survive until the reply, so reuse the old slot.
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(effect, location);
            owner.EmitAtomTest(0, accepted.Name, failure);
            EmitOwnedRecordHeap(3, 0);
            EmitMessagePair(reply, YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            EmitMessageSource(send, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            EmitColumnMatchFailure(
                failure,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private void SaveReplyField(int index, int slot)
        {
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, slot);
        }

        private void EmitSavedKeyComparison(int failure, int slot)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, slot);
        }
    }
}
