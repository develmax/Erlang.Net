namespace Erlang;

internal static class BeamReceiveBinaryExecution
{
    internal static bool Execute(BeamLinkedCode code, BeamRegisterState registers, int start)
    {
        BeamInstruction match = BeamReceiveBinaryPairs.Match(code, start);
        var operands = code.Instructions[start].Operands;
        // Ordinary Read deliberately refuses incoming opaque contexts/positions.
        // Never reuse a mutable context retained in the before-receive snapshot.
        if (BeamRegisterAccess.Read(code, registers, operands[1]) is not BitString binary)
            return false;
        registers.CheckLive((int)operands[2].Value);
        registers.WriteBinaryMatchContext(operands[3], new(binary));

        return BeamBinaryExecution.Match(code, registers, match.Operands);
    }
}
