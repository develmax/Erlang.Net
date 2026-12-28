using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static SsaCheckNames;

internal static partial class SsaCaptureAdmission
{
    private static void VerifyRejections(Term capture, List<FunctionTerm> functions)
    {
        var bytes = Convert.FromHexString(Fingerprint);
        var code = new EtfLocalFunctionCode(
            Term.A(Module),
            DefinitionsIndex,
            DefinitionsIndex,
            (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes) >> LibraryCheckNames.UniqueShift),
            new BitString(bytes)
        );
        Term[] environment = [];
        _ = Inert(code, InstructionArity, environment);
        Reject(() => Inert(code with { Module = Term.A(CompilerCheckNames.Graph) }, InstructionArity, environment));
        Reject(() => Inert(code with { Index = UsesIndex }, InstructionArity, environment));
        Reject(() => Inert(code with { OldIndex = UsesIndex }, InstructionArity, environment));
        Reject(() => Inert(code with { Index = UsesIndex + 1, OldIndex = UsesIndex + 1 }, InstructionArity, environment));
        Reject(() => Inert(code with { OldUnique = code.OldUnique + 1 }, InstructionArity, environment));
        bytes[^1] ^= 1;
        Reject(() => Inert(code with { Unique = new BitString(bytes) }, InstructionArity, environment));
        Reject(() => Inert(code, BlockArity, environment));
        Reject(() => Inert(code with { Index = UsesIndex, OldIndex = UsesIndex }, InstructionArity, environment));
        Reject(() => Inert(code, InstructionArity, [.. environment, Nil.Value]));
        Reject(() => CheckFrames(capture, [.. functions.Skip(1)]));
        Reject(() => CheckFrames(capture, [.. functions, functions[0]]));
    }

    private static void Reject(Action test)
    {
        try
        {
            test();
        }
        catch (InvalidDataException)
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }
}
