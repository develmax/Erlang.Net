using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMonitoredChoice(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: null }
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable table],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable ownerName, Expr.Variable id, ..] } read, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable pid], Guard: var test, Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call
                                        {
                                            Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Variable target]
                                        } watch
                                    },
                                Expr.Receive
                                    {
                                        Timeout: null, After: null, Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                {
                                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                        Erlang.Pattern.Variable token, Erlang.Pattern.Literal type, Erlang.Pattern.Variable process,
                                        Erlang.Pattern.Variable unused]
                                                }], Body: var result
                                            }]
                                    }]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal bypass], Body: var other }]
                        } decision
                    }]
                || !DistinctBindings(
                    key,
                    table,
                    pid,
                    reference
                ) || !IndependentVariables(
                    [unused],
                    key,
                    table,
                    pid,
                    reference
                )
                || table.Name != ownerName.Name || key.Name != id.Name || !IsUnaryEntryTest(test, AutoImportNames.IsPid, pid)
                || pid.Name != target.Name || token.Name != reference.Name || process.Name != pid.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || read.Arguments.Count >= FirstReservedXRegister
                || !owner.ResolvesErlangBif(watch) || !TryFoldSourceConstant(result, out var answer)
                || !TryFoldSourceConstant(other, out var fallback) || !fallback.Equals(bypass.Value))
                return false;

            var constants = new List<Term>();
            foreach (var arg in read.Arguments.Skip(2))
            {
                if (!TryFoldSourceConstant(arg, out var term))
                    return false;

                constants.Add(term);
            }

            int scan = Label();
            int next = Label();
            int wait = Label();
            int alternate = Label();
            int invalid = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 3);
            for (int index = constants.Count - 1; index >= 0; index--)
                owner.EmitConstant(constants[index], index + 2);

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 2);
            EmitProjectionTest(IsPid, 0, alternate);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(kind.Value, 0);
            EmitBranchCall(watch, at);
            SaveOutgoingX(0, 0);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ReceiveMarkerUse, XRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                5,
                tag,
                next
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(0, 3, 0);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(type.Value);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(0, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(2, PidTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(3);
            Mark(next);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            Mark(alternate);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(bypass.Value);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }
    }
}
