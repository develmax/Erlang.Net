using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using D = DirectOtpDiagnostics;

internal sealed partial class DirectOtpTraversalGraph
{
    private readonly string? lookup;
    private int lookupSites;

    // A public map lookup keeps its export. At its sole local use the
    // release expands the two map clauses in the caller. Retain this only
    // for an explicit source pin and a checked lookup-with-default shape.
    internal object[]? ExpandedLookup(string name, int arity)
    {
        if (lookup is null || lookup != DirectOtpEmitter.Mfa(name, arity))
            return null;
        if (!Compiler || Data || arity != 2 || !Export(name, arity) || Inline(name, arity)
            || !functions.TryGetValue(lookup, out var function)
            || P.Each(function[4]).ToArray() is not [object[] clause]
            || clause is not [N.Clause, _, var args, var guards, var body] || P.Each(guards).Any()
            || P.Each(args).ToArray() is not [object[] key, object[] map]
            || key is not [N.Variable, _, string index] || map is not [N.Variable, _, string source]
            || index == source || index == N.Ignored || source == N.Ignored
            || P.Each(body).ToArray() is not [object[] select]
            || select is not [N.Case, _, object[] subject, var branches]
            || subject is not [N.Variable, _, string input] || input != source
            || P.Each(branches).ToArray() is not [object[] match, object[] fallback]
            || match is not [N.Clause, _, var heads, var filters, var result] || P.Each(filters).Any()
            || P.Each(heads).ToArray() is not [object[] head] || head is not [N.Map, _, var fields]
            || P.Each(fields).ToArray() is not [object[] field]
            || field is not [T.ExactField, _, object[] lookupKey, object[] entry]
            || lookupKey is not [N.Variable, _, string requested] || requested != index
            || entry is not [N.Variable, _, string found] || found == source || found == index || found == N.Ignored
            || P.Each(result).ToArray() is not [object[] returned] || returned is not [N.Variable, _, string value] || found != value
            || fallback is not [N.Clause, _, var defaults, var condition, var otherwise] || P.Each(condition).Any()
            || P.Each(defaults).ToArray() is not [object[] empty] || empty is not [N.Map, _, var pairs] || P.Each(pairs).Any()
            || P.Each(otherwise).ToArray() is not [object[] literal] || literal is not [N.Literal, _, _])
            throw new InvalidDataException(D.Pin);
        lookupSites++;

        return clause;
    }
}
