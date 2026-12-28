using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;

// Each fixture admits only its own closed function identities. The reader
// never supplies executable closures or external functions. The ordinary
// ETF decoder keeps its own defaults.
internal sealed class CapturedFunctionAdmission
{
    private string Module { get; }
    private string Fingerprint { get; }
    private int ClosureArity { get; }
    private int LastIndex { get; }

    internal static readonly CapturedFunctionAdmission Formatter = new(
        CompilerCheckNames.Pretty,
        CompilerCheckNames.Fingerprint,
        CompilerCheckNames.ClosureArity,
        CompilerCheckNames.ClosureIndex
    );
    internal static readonly CapturedFunctionAdmission Characters = new(
        DataCheckNames.Unicode,
        DataCheckNames.Fingerprint,
        DataCheckNames.ClosureArity,
        DataCheckNames.LastIndex
    );

    internal static readonly CapturedFunctionAdmission Literals = new(
        AssemblerCheckNames.Module,
        AssemblerCheckNames.Fingerprint,
        AssemblerCheckNames.ClosureArity,
        AssemblerCheckNames.ClosureIndex
    );

    private CapturedFunctionAdmission(
        string module,
        string fingerprint,
        int arity,
        int lastIndex
    )
    {
        Module = module;
        Fingerprint = fingerprint;
        ClosureArity = arity;
        LastIndex = lastIndex;
    }

    internal Term ReadClosed(byte[] bytes)
    {
        Reject(() => ExternalTermFormat.Decode(bytes));
        Term term = Read(bytes);
        Reject(() => ExternalTermFormat.Decode(bytes));

        return term;
    }

    internal Term Read(byte[] bytes)
    {
        var decoded = ExternalTermFormat.DecodeOne(
            bytes,
            new EtfDecodeOptions { LocalFunctionFactory = Inert }
        );
        if (decoded.Used != bytes.Length)
            throw new InvalidDataException(Invalid);

        return decoded.Term;
    }

    private FunctionTerm Inert(
        EtfLocalFunctionCode code,
        int arity,
        IReadOnlyList<Term> environment
    )
    {
        byte[] unique = code.Unique.ToArray();
        if (code.Module.Name != Module || code.Index < 0 || code.Index > LastIndex || code.OldIndex != code.Index
            || arity != ClosureArity || environment.Count != 0 || Convert.ToHexString(unique) != Fingerprint
            || code.OldUnique != BinaryPrimitives.ReadUInt32BigEndian(unique) >> LibraryCheckNames.UniqueShift)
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

    private static void Reject(Func<Term> decode)
    {
        try
        {
            decode();
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    internal async Task Verify(ProcessContext context)
    {
        var options = new EtfEncodingOptions { FunctionOwner = context.Self };
        byte[] bytes = Convert.FromHexString(Fingerprint);
        int old = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes) >> LibraryCheckNames.UniqueShift);
        var identity = new LocalFunctionIdentity(
            Term.A(Module),
            null,
            LastIndex,
            old,
            new BitString(bytes)
        );

        FunctionTerm Local(LocalFunctionIdentity code, int arity, params Term[] captures)
            => new(
                code,
                arity,
                captures,
                (_, _) => throw new InvalidOperationException(Invalid)
            );

        var expected = Local(identity, ClosureArity);
        byte[] sample = ExternalTermFormat.Encode(expected, options);
        Reject(() => ExternalTermFormat.Decode(sample));
        var inert = (FunctionTerm)Read(sample);
        if (!inert.Equals(expected))
            throw new InvalidDataException(Invalid);
        Reject(() => ExternalTermFormat.Decode(sample));
        Reject(() => TraversalCapture.Read(sample, library: false));
        Reject(() => TraversalCapture.Read(sample, library: true));
        foreach (var other in new[] { Formatter, Characters, Literals })
            if (other != this)
                Reject(() => other.Read(sample));

        void Disallow(FunctionTerm value) => Reject(() => Read(ExternalTermFormat.Encode(value, options)));
        Disallow(Local(identity with { Index = LastIndex + 1 }, ClosureArity));
        Disallow(Local(identity with { LegacyIndex = LastIndex + 1 }, ClosureArity));
        Disallow(Local(identity with { OldUnique = old + 1 }, ClosureArity));
        Disallow(Local(identity with { Module = Term.A(ErlangModule) }, ClosureArity));
        bytes[^1] ^= 1;
        Disallow(Local(identity with { Unique = new BitString(bytes) }, ClosureArity));
        Disallow(Local(identity, ClosureArity + 1));
        Disallow(Local(identity, ClosureArity, Nil.Value));
        var external = new ExternalFunctionIdentity(Term.A(Lists), Term.A(Reverse), ClosureArity);
        Disallow(new FunctionTerm(external, (_, _) => throw new InvalidOperationException(Invalid)));
        try
        {
            await inert.Invoke(context, Enumerable.Repeat<Term>(Nil.Value, ClosureArity).ToArray());
        }
        catch (InvalidDataException)
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }
}
