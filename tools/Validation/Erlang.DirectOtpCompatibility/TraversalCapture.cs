using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;

// Only allow explicitly selected external callbacks from each fixture.
// Local funs embedded by ERTS in the expected errors are inert terms for
// exact comparison of identity and captures.
internal static class TraversalCapture
{
    internal static Term Read(string path, bool library = false)
        => Read(File.ReadAllBytes(path), library);

    internal static Term Read(byte[] bytes, bool library)
    {
        var decoded = ExternalTermFormat.DecodeOne(
            bytes,
            new EtfDecodeOptions
            {
                ExternalFunctionFactory = (identity, safe) => External(identity, safe, library),
                LocalFunctionFactory = (code, arity, environment) => ExpectedFunction(
                    code,
                    arity,
                    environment,
                    library
                )
            }
        );
        if (decoded.Used != bytes.Length)
            throw new InvalidDataException(Invalid);

        return decoded.Term;
    }

    private static FunctionTerm External(ExternalFunctionIdentity identity, bool safe, bool library)
    {
        bool allowed = library
            ? identity.Module.Name == ErlangModule && LibraryCheckNames.Externals.Contains((identity.Function.Name, identity.Arity))
            : identity.Module.Name == Lists && identity.Function.Name == Reverse && identity.Arity is 1 or 2;
        if (safe || !allowed)
            throw new InvalidDataException(Invalid);

        return new FunctionTerm(
            identity,
            (execution, arguments) => ((ProcessContext)execution).Runtime.Modules.Call(
                (ProcessContext)execution,
                identity.Module.Name,
                identity.Function.Name,
                arguments.ToArray()
            )
        );
    }

    private static FunctionTerm ExpectedFunction(
        EtfLocalFunctionCode code,
        int arity,
        IReadOnlyList<Term> environment,
        bool library
    )
    {
        byte[] identityBytes = code.Unique.ToArray();
        bool allowed = library
            ? code.Index == code.OldIndex
                && code.OldUnique == BinaryPrimitives.ReadUInt32BigEndian(identityBytes) >> LibraryCheckNames.UniqueShift
                && LibraryCheckNames.ExpectedFunctions.Contains((code.Module.Name, code.Index, arity, environment.Count, Convert.ToHexString(identityBytes)))
            : code.Module.Name == BeamUtils && code.Index == 0 && arity == 1 && environment.Count == 2;
        if (!allowed)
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
