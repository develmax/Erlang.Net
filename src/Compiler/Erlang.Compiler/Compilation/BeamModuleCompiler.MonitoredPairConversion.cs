using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMonitoredPairConversion(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Variable watched]
                                } monitor
                            },
                        Expr.Call detach,
                        Expr.Call { DynamicRemote: false, Function: AutoImportNames.Exit, Arguments: [Expr.Variable target, var why] } signal,
                        Expr.Receive
                            {
                                Timeout: null, After: null,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Tuple match], Body: var response },
                                { Guard: null, Patterns: [Erlang.Pattern.Tuple fallback], Body: var other }
                            ]
                            }
                    ]
                        }
                    }]
                || !DistinctBindings(input, reference) || !IsUnaryEntryTest(guard, AutoImportNames.IsPid, input)
                || !IsDirectStateBif(detach, AutoImportNames.Unlink, input.Name)
                || watched.Name != input.Name || target.Name != input.Name
                || !owner.ResolvesErlangBif(monitor) || !owner.ResolvesErlangBif(signal)
                || !TryFoldSourceConstant(why, out var reason) || !TryFoldSourceConstant(response, out var answer)
                || match.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable first, .., Erlang.Pattern.Literal terminal]
                || fallback.Items is not [Erlang.Pattern.Literal kindOfMessage, Erlang.Pattern.Variable second, .., Erlang.Pattern.Variable payload]
                || match.Items.Count != fallback.Items.Count || !tag.Equals(kindOfMessage.Value)
                || first.Name != reference.Name || second.Name != reference.Name
                || !IndependentVariables(match.Items.Skip(2).SkipLast(1), input, reference)
                || !IndependentVariables(fallback.Items.Skip(2), input, reference)
                || ReadWrappedPairConversion(other, payload) is not { } transform)
            {
                return false;
            }

            // Both clauses compare the same newly created reference,
            // so no older message can match either arm of the receive.
            int scan = Label();
            int convert = Label();
            int mismatch = Label();
            int wait = Label();
            EmitProjectionTest(IsPid, 0, failure);
            EmitFrameAllocation(1, 2);
            SaveOutgoingX(0, 1);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(kind.Value, 0);
            var at = EmitBranchCall(monitor with
            {
                Module = ErlangModuleNames.Module
            }, location);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(detach with
            {
                Module = ErlangModuleNames.Module
            }, at);
            owner.EmitConstant(reason, 1);
            ReloadOutgoingY(1, 0);
            owner.InitStackSlot(1);
            EmitBranchCall(signal with
            {
                Module = ErlangModuleNames.Module
            }, at);
            owner.Op(ReceiveMarkerUse, YRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                match.Items.Count,
                tag,
                mismatch
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, match.Items.Count - 1, 0);
            EmitColumnComparison(0, terminal.Value, convert);
            Accept(false);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(2);
            Mark(convert);
            Accept(true);
            EmitWrappedPairConversion(transform, 2);
            Mark(mismatch);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            void Accept(bool reserve)
            {
                owner.Op(ExactEqualTest, LabelTag, mismatch);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(0, ReferenceTypeBits, registerTag: YRegisterTag);
                if (reserve)
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                }

                owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
                owner.instructions.WriteByte(RemoveMessage);
            }
        }
    }
}
