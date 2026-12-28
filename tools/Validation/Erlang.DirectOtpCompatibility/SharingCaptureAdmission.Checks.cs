using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static SharingCheckNames;

internal static partial class SharingCaptureAdmission
{
    private static void VerifyRejections(Term capture, List<FunctionTerm> functions)
    {
        var bytes = Convert.FromHexString(Fingerprint);
        var code = new EtfLocalFunctionCode(
            Term.A(Module),
            Embed,
            Embed,
            (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes) >> LibraryCheckNames.UniqueShift),
            new BitString(bytes)
        );
        Term[] environment = [Term.Tuple(Term.A(Variable), Term.I(1))];
        _ = Inert(code, ListArity, environment);
        Reject(() => Inert(code with { Module = Term.A(CompilerCheckNames.Graph) }, ListArity, environment));
        Reject(() => Inert(code with { Index = Phi }, ListArity, environment));
        Reject(() => Inert(code with { OldIndex = Phi }, ListArity, environment));
        Reject(() => Inert(code with { Index = InitElements + 1, OldIndex = InitElements + 1 }, ListArity, environment));
        Reject(() => Inert(code with { OldUnique = code.OldUnique + 1 }, ListArity, environment));
        bytes[^1] ^= 1;
        Reject(() => Inert(code with { Unique = new BitString(bytes) }, ListArity, environment));
        Reject(() => Inert(code, MapArity, environment));
        Reject(() => Inert(code, ListArity, []));
        Reject(() => Inert(code, ListArity, [.. environment, Nil.Value]));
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
