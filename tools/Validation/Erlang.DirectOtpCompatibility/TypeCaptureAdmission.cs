using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static TypeCheckNames;

// convert_ext/2 failures include the private converter in do_convert_ext/3
// arguments. Reconstruct only these two identities for exact term equality.
internal static partial class TypeCaptureAdmission
{
    internal static LinkedCheckModule[] InRuntime(ProcessRuntime runtime, byte[] bytes, Term original)
    {
        using var scope = runtime.EnterAtomScope();
        foreach (string atom in RecordAtoms)
            AtomNameRegistry.Observe(atom);
        var ordinals = RecordAtoms.Select(AtomNameRegistry.IndexOf).ToArray();
        if (!ordinals.SequenceEqual(ordinals.Order()) || ordinals.Distinct().Count() != RecordAtoms.Length)
            throw new InvalidDataException(Invalid);
        Term capture = Read(bytes);
        if (!capture.Equals(original))
            throw new InvalidDataException(Invalid);

        return Cons.Items(capture).Cast<TupleTerm>().Select(row => new LinkedCheckModule(row, Run)).ToArray();
    }

    internal static Term Read(byte[] bytes)
    {
        Reject(() => ExternalTermFormat.Decode(bytes));
        var term = Decode(bytes);
        Reject(() => ExternalTermFormat.Decode(bytes));

        return term;
    }

    internal static Term Decode(byte[] bytes)
    {
        var decoded = ExternalTermFormat.DecodeOne(
            bytes,
            new EtfDecodeOptions { LocalFunctionFactory = Inert }
        );
        if (decoded.Used != bytes.Length)
            throw new InvalidDataException(Invalid);

        return decoded.Term;
    }

    private static FunctionTerm Inert(
        EtfLocalFunctionCode code,
        int arity,
        IReadOnlyList<Term> environment
    )
    {
        byte[] unique = code.Unique.ToArray();
        if (code.Module.Name != Module || code.Index is not (From26 or From27) || code.OldIndex != code.Index
            || arity != MapperArity || Convert.ToHexString(unique) != Fingerprint
            || code.OldUnique != BinaryPrimitives.ReadUInt32BigEndian(unique) >> LibraryCheckNames.UniqueShift)
            throw new InvalidDataException(Invalid);
        if (code.Index == From27 ? environment.Count != 0
            : environment is not [FunctionTerm { LocalIdentity.Index: From27, Arity: MapperArity, Environment.Count: 0 }])
            throw new InvalidDataException(Invalid);
        var identity = new LocalFunctionIdentity(
            code.Module,
            null,
            code.Index,
            code.OldUnique,
            code.Unique,
            code.OldIndex
        );

        return new FunctionTerm(
            identity,
            arity,
            environment,
            (_, _) => throw new InvalidDataException(Invalid)
        );
    }
}
