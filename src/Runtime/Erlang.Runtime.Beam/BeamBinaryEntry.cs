using static Erlang.BeamBinaryEntryProtocol;
using System.Numerics;

namespace Erlang;

internal static class BeamBinaryEntry
{
    internal static void RequireEntry(BeamLinkedCode code, BeamLinkedFunction function, BeamRegisterState registers)
    {
        BigInteger allowed = ContextMask(code, function);
        bool required = RequiresContext(code, function);
        for (int index = 0; index < function.Arity; index++)
        {
            BeamRegisterSlot slot = registers.ReadSlot(new(BeamOperandParameters.X, index));
            bool accepts = (allowed & (BigInteger.One << index)) != 0;
            if (slot.Kind == BeamRegisterSlotKind.BinaryMatchContext && accepts)
                continue;
            if (slot.Kind != BeamRegisterSlotKind.Term || required && accepts)
                throw new InvalidDataException(BeamBinaryNames.InvalidContext);
        }
    }

    internal static Term SizeArgument(
        BeamLinkedCode code,
        BeamRegisterState registers,
        BeamExternalImport import,
        BeamOperand source
    )
    {
        if (import.Module == ErlangModuleNames.Module && import.Arity == 1
            && import.Function is BeamBinaryNames.BitSize or BeamBinaryNames.ByteSize
            && source.Kind is BeamOperandParameters.X or BeamOperandParameters.Y
            && registers.ReadSlot(source).Kind == BeamRegisterSlotKind.BinaryMatchContext)
        {
            BeamBinaryMatchContext match = registers.ReadBinaryMatchContext(source);

            return match.Source.SliceBits(match.Position, match.Source.BitLength - match.Position);
        }

        return BeamRegisterAccess.Read(code, registers, source);
    }
}
