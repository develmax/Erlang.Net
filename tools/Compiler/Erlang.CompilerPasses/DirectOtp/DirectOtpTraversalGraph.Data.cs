using D = DirectOtpDataNames;
using N = DirectOtpNames;
using P = Erlang.Compiler.Passes.PassPrimitives;
using S = DirectOtpServiceNames;

internal sealed partial class DirectOtpTraversalGraph
{
    private bool tupleArityTest;
    internal bool NegatedIntegerTest { get; set; }

    // A local function with only tuple outcomes of different sizes can
    // lead OTP to test tuple_size instead of is_tuple and test_arity.
    // Require both the source pattern and the local return shapes.
    internal void ObserveTupleMatch(
        object[] pattern,
        object source,
        IReadOnlyDictionary<string, DirectOtpValue> bindings
    )
    {
        if (pattern is not [N.Tuple, _, var fields] || source is not object[] application
            || application is not [N.Call, _, object[] local, var inputs]
            || local is not [N.Literal, _, string name])
            return;
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in P.Each(fields))
        {
            if (item is not object[] slot || slot is not [N.Variable, _, string key]
                || key == N.Ignored || bindings.ContainsKey(key) || !bound.Add(key))
                return;
        }
        string target = DirectOtpEmitter.Mfa(name, P.Each(inputs).Count());
        if (!functions.TryGetValue(target, out var function)
            || P.Each(function[4]).ToArray() is not [object[] clause]
            || P.Each(clause[4]).ToArray() is not [object[] body]
            || body is not [N.Case, _, _, var alternatives])
            return;
        var sizes = new HashSet<int>();
        foreach (var branch in P.Each(alternatives))
        {
            if (branch is not object[] rule || rule is not [N.Clause, _, _, _, var expressions]
                || P.Each(expressions).LastOrDefault() is not object[] result
                || result is not [N.Tuple, _, var elements])
                return;
            sizes.Add(P.Each(elements).Count());
        }
        if (sizes.Count > 1 && sizes.Contains(bound.Count))
            tupleArityTest = true;
    }

    private void DataImports(HashSet<string> used)
    {
        if (NegatedIntegerTest)
        {
            // The release implements not is_integer(X) by comparing the
            // result of is_integer/1 to false. Neither BIF needs a lookup.
            used.Add(N.IntegerGuardMfa);
            used.Add(S.ExactCall);
        }
        if (Module == DirectOtpXmlNames.Validate && functions.Values.Any(XmlWhitespace))
            used.Add(S.ExactCall);
        if (tupleArityTest && imports.Contains(D.TupleSize))
            used.Add(D.TupleSize);
    }
}
