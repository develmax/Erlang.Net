using Erlang;
using static CompilerCheckNames;
using static DirectCheckNames;

internal static class CompilerCapture
{
    internal static Term Read(byte[] bytes) => CapturedFunctionAdmission.Formatter.Read(bytes);

    internal static Task Verify(ProcessContext context) => CapturedFunctionAdmission.Formatter.Verify(context);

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
}
