using System.Security.Cryptography;

namespace Erlang;

public sealed class RuntimeNativeMetadataImage
{
    public string OriginalBeamSha256 { get; }

    public BitString NativeMd5 { get; }

    internal Term LoadModuleErrorLocation527 { get; }

    internal Term InheritedErrorLocation545 { get; }
    internal Term BadargInfoLocation545 { get; }
    internal Term BadargCauseLocation545 { get; }
    internal Term ErrorInfoLocation545 { get; }

    public RuntimeNativeMetadataImage(ReadOnlyMemory<byte> originalErlangBeam)
    {
        byte[] owned = originalErlangBeam.ToArray();
        BeamLinkedCode code = BeamLinkedCodeReader.Read(BeamStructureReader.Read(owned));
        if (code.Structure.Atoms[1] != RuntimeNativeMetadataNames.Module)
            throw new InvalidDataException(RuntimeNativeMetadataNames.Invalid);
        BeamLinkedFunction function = code.Exports.Single(value =>
            value.Name == RuntimeNativeMetadataNames.LoadModule
            && value.Arity == RuntimeNativeMetadataNames.LoadModuleArity);
        IReadOnlyList<Term> locations = BeamInstructionLocations.Read(code);
        Term? selected = null;
        bool found = false;
        for (int index = function.FirstInstructionIndex; index < function.EndInstructionIndex; index++)
        {
            BeamInstruction instruction = code.Instructions[index];
            if (instruction.Definition.Name is not (BeamLinkNames.ExternalCall
                or BeamLinkNames.ExternalTailCall or BeamOnLoadNames.ExternalLast))
                continue;
            BeamImport import = code.Structure.Imports[(int)instruction.Operands[1].Value];
            if (code.Structure.Atoms[import.ModuleAtomIndex] != RuntimeNativeMetadataNames.Module
                || code.Structure.Atoms[import.FunctionAtomIndex] != RuntimeNativeMetadataNames.Error
                || import.Arity != RuntimeNativeMetadataNames.ErrorArity)
                continue;
            Term location = locations[index];
            if (found && !selected!.Equals(location))
                throw new InvalidDataException(RuntimeNativeMetadataNames.Invalid);
            selected = location;
            found = true;
        }
        if (!found)
            throw new InvalidDataException(RuntimeNativeMetadataNames.Invalid);
        LoadModuleErrorLocation527 = selected!;
        InheritedErrorLocation545 = RuntimeNativeErrorMetadata.Inherited(code);
        BadargInfoLocation545 = RuntimeNativeErrorMetadata.BadargInfo(code);
        BadargCauseLocation545 = RuntimeNativeErrorMetadata.BadargCause(code);
        ErrorInfoLocation545 = RuntimeNativeErrorMetadata.ErrorInfo(code);
        NativeMd5 = BeamChecksumReader.Read(code);
        OriginalBeamSha256 = Convert.ToHexString(SHA256.HashData(owned));
    }
}
