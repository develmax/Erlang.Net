using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalGraph
{
    private readonly string? callbackIdentity;
    internal object[]? Callback { get; private set; }
    private bool NamedCallback { get; set; }

    // Release code inlines the small lookup-with-fallback helper into both
    // the ordinary function and the anonymous lists:map/2 callback.
    internal bool InlineCallback(string name, int arity)
    {
        string key = DirectOtpEmitter.Mfa(name, arity);

        return !exports.Contains(key) && arity == 3
            && P.Each(functions[key][4]).ToArray() is [object[] clause]
            && !P.Each(clause[3]).Any() && P.Each(clause[4]).ToArray() is [object[] body]
            && body is [N.Case, _, _, var arms]
            && P.Each(arms).ToArray() is [object[] success, object[] fallback]
            && P.Each(success[2]).ToArray() is [object[] map] && map is [N.Map, _, _]
            && P.Each(success[4]).ToArray() is [object[] result] && result is [N.Variable, _, _]
            && P.Each(fallback[2]).ToArray() is [object[] other] && other is [N.Variable, _, N.Ignored]
            && P.Each(fallback[4]).ToArray() is [object[] call]
            && call is [N.Call, _, object[] target, var arguments] && target is [N.Variable, _, _]
            && P.Each(arguments).Count() == 1;
    }

    internal static IEnumerable<string> Variables(object term)
    {
        if (term is object[] row)
        {
            if (row is [N.Variable, _, string variable])
                yield return variable;
            else
            {
                foreach (object field in row)
                {
                    foreach (string child in Variables(field))
                        yield return child;
                }
            }
        }
        else if (term is P.Link list)
        {
            foreach (object item in P.Each(list))
            {
                foreach (string child in Variables(item))
                    yield return child;
            }
        }
    }

    internal (string Name, string[] Captures) Lift(
        string caller,
        object[] lambda,
        IReadOnlyDictionary<string, DirectOtpValue> bindings
    )
    {
        if (callbackIdentity is null || Callback is not null || NamedCallback
            || lambda is not [T.Lambda, var position, object[] code])
            throw Unsupported(lambda);
        if (Manager && code is [N.Function, string target, 1L])
        {
            NamedCallback = true;

            return (target, []);
        }
        if (code is not [T.Alternatives, var clauses] || Manager)
            throw Unsupported(lambda);
        string name = "-" + caller + T.AnonymousSuffix;
        var captures = Variables(clauses).Where(bindings.ContainsKey)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var extra = captures.Select(variable => new object[] { N.Variable, position, variable }).ToArray();
        var entries = new List<object>();
        foreach (object branch in P.Each(clauses))
        {
            if (branch is not object[] row || row is not [N.Clause, var line, var heads, var guards, var body]
                || P.Each(heads).Count() != 1 || Variables(heads).Any(bindings.ContainsKey))
                throw Unsupported(branch);
            entries.Add(new object[] { N.Clause, line, P.From(P.Each(heads).Concat(extra)), guards, body });
        }
        int arity = 1 + captures.Length;
        Callback = [N.Function, position, name, (long)arity, P.From(entries)];
        if (!functions.TryAdd(DirectOtpEmitter.Mfa(name, arity), Callback))
            throw Unsupported(lambda);

        return (name, captures);
    }
}
