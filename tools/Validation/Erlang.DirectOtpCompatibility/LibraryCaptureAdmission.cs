using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static LibraryCheckNames;

internal static class LibraryCaptureAdmission
{
    private static void DefaultRejects(byte[] bytes)
    {
        try
        {
            ExternalTermFormat.Decode(bytes);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    private static void FixtureRejects(byte[] bytes, bool library = true)
    {
        try
        {
            TraversalCapture.Read(bytes, library);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    private static FunctionTerm RoundTrip(byte[] bytes, FunctionTerm expected)
    {
        // A fixture owns both factories. A subsequent ordinary decoder
        // must still reject functions when its options omit the factories.
        DefaultRejects(bytes);
        var actual = (FunctionTerm)TraversalCapture.Read(bytes, library: true);
        if (!expected.Equals(actual))
            throw new InvalidDataException(Invalid);
        FixtureRejects(bytes, library: false);
        DefaultRejects(bytes);

        return actual;
    }

    internal static async Task Verify(ProcessContext context)
    {
        if (Externals.Length != ExpectedExternalCount || ExpectedFunctions.Length != ExpectedLocalCount)
            throw new InvalidDataException(Invalid);

        static byte[] Export(string name, int arity, out FunctionTerm term)
        {
            var identity = new ExternalFunctionIdentity(Term.A(ErlangModule), Term.A(name), arity);
            term = new FunctionTerm(identity, (_, _) => throw new InvalidOperationException(Invalid));

            return ExternalTermFormat.Encode(term);
        }
        foreach (var (name, arity) in Externals)
        {
            byte[] bytes = Export(name, arity, out var term);
            RoundTrip(bytes, term);
            FixtureRejects(Export(name, arity + 1, out _));
        }
        var options = new EtfEncodingOptions { FunctionOwner = context.Self };
        foreach (var (module, index, arity, free, digest) in ExpectedFunctions)
        {
            byte[] bytes = Convert.FromHexString(digest);
            int old = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes) >> UniqueShift);
            var identity = new LocalFunctionIdentity(
                Term.A(module),
                null,
                index,
                old,
                new BitString(bytes)
            );

            FunctionTerm Local(LocalFunctionIdentity code, int size, int captures)
                => new(
                    code,
                    size,
                    Enumerable.Range(0, captures).Select(value => (Term)Term.I(value)),
                    (_, _) => throw new InvalidOperationException(Invalid)
                );

            var term = Local(identity, arity, free);
            var inert = RoundTrip(ExternalTermFormat.Encode(term, options), term);
            FixtureRejects(ExternalTermFormat.Encode(Local(identity with { LegacyIndex = index + 1 }, arity, free), options));
            FixtureRejects(ExternalTermFormat.Encode(Local(identity with { OldUnique = old + 1 }, arity, free), options));
            bytes[^1] ^= 1;
            FixtureRejects(ExternalTermFormat.Encode(Local(identity with { Unique = new BitString(bytes) }, arity, free), options));
            FixtureRejects(ExternalTermFormat.Encode(Local(identity, arity + 1, free), options));
            FixtureRejects(ExternalTermFormat.Encode(Local(identity, arity, free + 1), options));
            try
            {
                await inert.Invoke(context, Enumerable.Repeat<Term>(Nil.Value, arity).ToArray());
            }
            catch (InvalidDataException)
            {
                continue;
            }

            throw new InvalidDataException(Invalid);
        }
    }
}
