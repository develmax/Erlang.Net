namespace Erlang;

public sealed record BeamFile(
    string Module,
    IReadOnlyList<BeamFunctionSignature> Exports,
    IReadOnlyList<BeamFunctionImport> Imports,
    int MaximumOpcode
)
{
    // Structural inspection only. Loading and execution have separate admission checks.
    public static BeamFile Read(ReadOnlyMemory<byte> image)
        => Describe(BeamStructureReader.Read(image));

    // Import indexing never interprets ETF literals. This is not a loadability check.
    public static BeamFile ReadMetadata(ReadOnlyMemory<byte> image)
        => Describe(BeamStructureReader.Read(image, decodeLiterals: false));

    private static BeamFile Describe(BeamStructure structure)
    {

        string Atom(int index) => index > 0 && index < structure.Atoms.Count && structure.Atoms[index] is string value
            ? value
            : throw new InvalidDataException("Invalid BEAM atom index.");

        return new(
            Atom(1),
            Array.AsReadOnly(structure.Exports.Select(entry =>
                new BeamFunctionSignature(Atom(entry.FunctionAtomIndex), entry.Arity)).ToArray()),
            Array.AsReadOnly(structure.Imports.Select(entry =>
                new BeamFunctionImport(Atom(entry.ModuleAtomIndex), Atom(entry.FunctionAtomIndex), entry.Arity)).ToArray()),
            structure.Code.MaximumOpcode
        );
    }
}
