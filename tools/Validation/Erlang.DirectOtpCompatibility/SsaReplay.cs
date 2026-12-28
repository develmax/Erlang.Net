using Erlang;
using static SsaCheckNames;

internal static class SsaReplay
{
    // Recreate only the six external functions selected by the fixture.
    // No ETF function values or private callbacks are admitted here.
    internal static ValueTask<Term> Call(ProcessContext context, LinkedCase test)
    {
        if (test.Probe.Module != Module || test.Probe.Arguments is not [var first, var second, _, _])
            throw new InvalidDataException(DirectCheckNames.Invalid);
        string operation = test.Probe.Function;
        bool split = operation is SplitAfter or SplitBefore;
        if ((split ? second : first) is not TupleTerm { Items: [Atom owner, Atom function, Integer arity] })
            throw new InvalidDataException(DirectCheckNames.Invalid);
        int expected = (operation, owner.Name, function.Name) switch
        {
            (FoldBlocks, CompilerCheckNames.Maps, CompilerCheckNames.Put) => 3,
            (FoldInstructions, Ordsets, Insert) => 2,
            (MapFoldBlocks, DirectCheckNames.ErlangModule, MakeTuple) => 3,
            (MapFoldInstructions or FlatMapFoldInstructions, CompilerCheckNames.Maps, Take) => 2,
            (SplitAfter or SplitBefore, DirectCheckNames.ErlangModule, IntegerPredicate or TuplePredicate) => 1,
            _ => throw new InvalidDataException(DirectCheckNames.Invalid)
        };
        if (arity.Value != expected)
            throw new InvalidDataException(DirectCheckNames.Invalid);

        var identity = new ExternalFunctionIdentity(owner, function, expected);
        Term[] args = [.. test.Probe.Arguments];
        args[split ? 1 : 0] = context.Runtime.Functions.External(context.Runtime, identity);

        return test.Invoke(context, args);
    }
}
