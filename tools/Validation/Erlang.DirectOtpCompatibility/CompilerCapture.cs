using System.Buffers.Binary;
using Erlang;
using static CompilerCheckNames;
using static DirectCheckNames;

// Only the expected error stacks carry local funs. There is no factory
// for external calls and the admitted values all reject execution.
internal static class CompilerCapture
{
    internal static Term Read(byte[] bytes)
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
        if (code.Module.Name != Pretty || code.Index != ClosureIndex || code.OldIndex != code.Index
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

    // Flat key arrays used by owned BEAM arguments retain the physical
    // order fixed when ETF maps are constructed. Perform the second decode
    // in the target VM. Both the arguments and expected terms must survive
    // this step unchanged under exact Erlang equality.
    internal static LinkedCheckModule[] InRuntime(ProcessRuntime runtime, byte[] bytes, Term original)
    {
        using var scope = runtime.EnterAtomScope();
        foreach (string atom in GraphAtoms)
            AtomNameRegistry.Observe(atom);
        var ordinals = GraphAtoms.Select(AtomNameRegistry.IndexOf).ToArray();
        if (!ordinals.SequenceEqual(ordinals.Order()) || ordinals.Distinct().Count() != GraphAtoms.Length)
            throw new InvalidDataException(Invalid);
        Term capture = Read(bytes);
        if (!capture.Equals(original))
            throw new InvalidDataException(Invalid);

        return Cons.Items(capture).Cast<TupleTerm>().Select(row => new LinkedCheckModule(row, Run)).ToArray();
    }

    internal static ValueTask<Term> FoldGraph(ProcessContext context, LinkedCase test)
    {
        if (test.Probe is not { Module: Graph, Function: FoldVertices }
            || test.Probe.Arguments is not [var graph, TupleTerm spec, MapTerm initial]
            || spec.Items is not [Atom { Name: Maps }, Atom { Name: Put }, Integer count]
            || count.Value != PutArity)
            throw new InvalidDataException(Invalid);
        var identity = new ExternalFunctionIdentity(Term.A(Maps), Term.A(Put), PutArity);
        FunctionTerm callback = context.Runtime.Functions.External(context.Runtime, identity);

        return test.Invoke(context, [graph, callback, initial]);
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

    internal static async Task Verify(ProcessContext context)
    {
        var options = new EtfEncodingOptions { FunctionOwner = context.Self };
        byte[] bytes = Convert.FromHexString(Fingerprint);
        int old = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes) >> LibraryCheckNames.UniqueShift);
        var identity = new LocalFunctionIdentity(
            Term.A(Pretty),
            null,
            ClosureIndex,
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

        void Disallow(FunctionTerm value) => Reject(() => Read(ExternalTermFormat.Encode(value, options)));
        Disallow(Local(identity with { Index = ClosureIndex + 1 }, ClosureArity));
        Disallow(Local(identity with { LegacyIndex = ClosureIndex + 1 }, ClosureArity));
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
