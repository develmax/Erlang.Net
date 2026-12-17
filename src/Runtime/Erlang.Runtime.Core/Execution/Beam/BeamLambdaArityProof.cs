namespace Erlang;

internal static class BeamLambdaArityProof
{
    // OTP can drop the success continuation when a known local fun
    // is called with the wrong arity (beam_ssa_type, beam_validator).
    // Require its reaching definition in this block. A type table entry
    // alone, or a handler just after the call, never proves badarity.
    internal static bool AlwaysFails(BeamLinkedCode code, BeamLinkedFunction function, int callPc)
    {
        var call = code.Instructions[callPc];
        if (call.Definition.Name != BeamLambdaNames.Call)
        {
            return false;
        }

        var target = call.Operands[2];
        for (int pc = callPc - 1; pc >= function.FirstInstructionIndex; pc--)
        {
            var instruction = code.Instructions[pc];
            var operands = instruction.Operands;
            switch (instruction.Definition.Name)
            {
                case BeamLinkNames.Line:
                case BeamLinkNames.EqualityTest:
                    break;
                case BeamTryNames.Install:
                    if (SameRegister(target, operands[0]))
                    {
                        return false;
                    }
                    break;
                case BeamLinkNames.Allocate:
                case BeamLinkNames.AllocateHeap:
                    if (target.Kind != BeamOperandParameters.X || target.Value >= operands[^1].Value)
                    {
                        return false;
                    }
                    break;
                case BeamLinkNames.HeapTest:
                    if (target.Kind == BeamOperandParameters.X && target.Value >= operands[^1].Value)
                    {
                        return false;
                    }
                    break;
                case BeamLinkNames.Move:
                    if (SameRegister(target, operands[1]))
                    {
                        target = operands[0];
                        if (target.Kind is not (BeamOperandParameters.X or BeamOperandParameters.Y))
                        {
                            return false;
                        }
                    }
                    break;
                case BeamLambdaNames.Create:
                    if (!SameRegister(target, operands[1]))
                    {
                        break;
                    }

                    var lambda = code.Lambdas[(int)operands[0].Value];
                    int arity = lambda.TotalArity - lambda.FreeVariables;

                    return arity >= 0 && arity != call.Operands[1].Value;
                default:
                    // Includes labels (possibly other predecessors), calls
                    // and instructions whose writes we have not modelled.
                    return false;
            }
        }

        return false;
    }

    private static bool SameRegister(BeamOperand left, BeamOperand right) =>
        left.Kind == right.Kind && left.Value == right.Value;
}
