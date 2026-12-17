namespace Erlang;

internal static class BeamRaiseEmptyTraceProof
{
    // Ordinary calls use the class facts from the frame validator.
    // Tail calls are also queried from outside the current function and
    // therefore have to prove both operands in their own basic block.
    internal static bool Prove(BeamLinkedCode code, BeamLinkedFunction function, int callPc) =>
        Prove(
            code,
            function,
            callPc,
            tail: false
        );

    internal static bool ProveTail(BeamLinkedCode code, BeamLinkedFunction function, int callPc) =>
        Prove(
            code,
            function,
            callPc,
            tail: true
        );

    private static bool Prove(
        BeamLinkedCode code,
        BeamLinkedFunction function,
        int callPc,
        bool tail
    )
    {
        if (callPc < function.FirstInstructionIndex || callPc >= function.EndInstructionIndex)
        {
            return false;
        }

        BeamInstruction call = code.Instructions[callPc];
        if (tail ? call.Definition.Name is not (BeamLinkNames.ExternalTailCall or BeamOnLoadNames.ExternalLast)
            : call.Definition.Name != BeamLinkNames.ExternalCall)
        {
            return false;
        }

        BeamImport import = code.Structure.Imports[(int)call.Operands[1].Value];
        if (import.Arity != BeamRaiseEmptyTraceNames.Arity
            || code.Structure.Atoms[import.ModuleAtomIndex] != ErlangModuleNames.Module
            || code.Structure.Atoms[import.FunctionAtomIndex] != ErlangRaiseBifNames.Raise)
        {
            return false;
        }

        bool validClass = !tail;
        bool emptyTrace = false;
        for (int pc = callPc - 1; pc >= function.FirstInstructionIndex; pc--)
        {
            BeamInstruction instruction = code.Instructions[pc];
            if (instruction.Definition.Name is BeamLinkNames.Line or BeamOnLoadNames.InitY)
            {
                continue;
            }

            if (instruction.Definition.Name != BeamLinkNames.Move)
            {
                return false;
            }

            BeamOperand target = instruction.Operands[1];
            if (target.Kind != BeamOperandParameters.X)
            {
                continue;
            }

            // The nearest write owns the value. Never cross a join or
            // recover an overwritten literal from an earlier assignment.
            BeamOperand source = instruction.Operands[0];
            if (!emptyTrace && target.Value == BeamTryParameters.RawRaiseTraceRegister)
            {
                if (source.Kind != BeamOperandParameters.Nil)
                {
                    return false;
                }

                emptyTrace = true;
            }

            if (!validClass && target.Value == BeamTryParameters.RawRaiseClassRegister)
            {
                if (source.Kind != BeamOperandParameters.Atom
                    || code.Structure.Atoms[(int)source.Value] is not
                        (ErlangExceptionClasses.Error or ErlangExceptionClasses.Exit or ErlangExceptionClasses.Throw))
                {
                    return false;
                }

                validClass = true;
            }

            if (emptyTrace && validClass)
            {
                return true;
            }
        }

        return false;
    }
}
