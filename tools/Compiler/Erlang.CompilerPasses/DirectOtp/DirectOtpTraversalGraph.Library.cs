using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using L = DirectOtpLibraryNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalGraph
{
    private readonly DirectOtpPlan.Callback[] sites;
    private readonly string[] folded;

    internal bool Folded(string name, int arity)
        => folded.Contains(DirectOtpEmitter.Mfa(name, arity), StringComparer.Ordinal);

    // An inlined lambda has an ordinary FunT entry and a separate clause
    // failure entry. Free variables belong to the former only.
    internal DirectOtpPlan.Callback? FailureEntry(string name, bool exhaustive)
    {
        var site = Array.Find(sites, candidate => candidate.Name == name);
        if (site is null)
            return null;
        if (exhaustive || site.Free == 0)
        {
            if (site.ClauseName is not null)
                throw Unsupported(name);

            return null;
        }
        if (Module == DirectOtpXmlNames.Validate && DirectOtpXmlNames.ClauseName(name) is string expected)
        {
            if (site.ClauseName != expected)
                throw Unsupported(name);

            return site;
        }
        int suffix = site.Name.IndexOf(L.AnonymousSuffix, StringComparison.Ordinal);
        if (suffix < 1 && Compiler)
            suffix = site.Name.IndexOf(DirectOtpCompilerNames.LambdaSuffix, StringComparison.Ordinal);
        if (Module == DirectOtpCallTypeNames.Module && name == DirectOtpCallTypeNames.TypesLambda)
        {
            if (site.ClauseName != DirectOtpCallTypeNames.TypesFailure)
                throw Unsupported(name);

            return site;
        }
        if (suffix < 1 || site.ClauseName != site.Name[..suffix] + L.ClauseSuffix)
            throw Unsupported(name);

        return site;
    }

    private readonly HashSet<int> issued = [];
    internal List<object[]> Lifted { get; } = [];

    internal DirectOtpPlan.Callback LocalReference(string target, int arity)
    {
        string key = DirectOtpEmitter.Mfa(target, arity);
        var site = Array.Find(sites, entry => entry.Name == target);
        if (!Compiler || callbackIdentity is null || site is null || site.Free != 0 || site.Arity != arity
            || !functions.ContainsKey(key) || site.ExpandedFrom is not null || site.ClauseName is not null
            || Inline(target, arity) || Folded(target, arity) || InlineCallback(target, arity))
            throw Unsupported(key);
        issued.Add(site.Index);

        return site;
    }

    // Some tiny lists:any/2 wrappers were folded into every caller. The
    // source pins retain each original edge, call line and release identity.
    internal bool Omitted(object[] function)
    {
        if (!Library || sites.Length == 0)
            return false;
        string key = DirectOtpEmitter.Mfa((string)function[2], (long)function[3]);

        return !exports.Contains(key) && sites.Any(site => site.ExpandedFrom == key)
            && !sites.Any(site => site.Name.StartsWith("-" + key + "-", StringComparison.Ordinal));
    }

    internal object[]? Expand(
        string caller,
        string method,
        int line,
        object[] expressions
    )
    {
        if (expressions.Length != 2)
            return null;
        string target = DirectOtpEmitter.Mfa(method, expressions.Length);
        var expansion = sites.SingleOrDefault(site => site.ExpandedFrom == target && site.At == line
            && site.Name.StartsWith("-" + caller + "-", StringComparison.Ordinal));
        if (expansion is null)
            return null;
        if (exports.Contains(target) || !functions.TryGetValue(target, out var prototype)
            || P.Each(prototype[4]).ToArray() is not [object[] rule]
            || rule is not [N.Clause, _, var parameters, var guard, var body] || P.Each(guard).Any()
            || P.Each(parameters).ToArray() is not [object[] first, object[] second]
            || first is not [N.Variable, _, string x] || second is not [N.Variable, _, string y] || x == y
            || expressions[0] is not object[] parameter || parameter is not [N.Variable, _, string same] || same != x
            || P.Each(body).ToArray() is not [object[] call] || call is not [N.Call, var at, object[] remote, var args]
            || remote is not [N.Remote, _, object[] module, object[] operation]
            || module is not [N.Literal, _, T.Lists] || operation is not [N.Literal, _, L.Any]
            || P.Each(args).ToArray() is not [object[] lambda, object[] list]
            || lambda is not [T.Lambda, _, object[] code] || list is not [N.Variable, _, string used] || used != y
            || Variables(lambda).Contains(y, StringComparer.Ordinal))
            throw Unsupported(target);
        object[] closure = [T.Lambda, lambda[1], code];
        expansions.Add(closure, expansion);

        return [N.Call, at, remote, P.From([closure, expressions[1]])];
    }

    private readonly Dictionary<object[], DirectOtpPlan.Callback> expansions = [];

    internal (DirectOtpPlan.Callback Site, string[] Captures) LiftLibrary(
        string caller,
        object[] lambda,
        IReadOnlyDictionary<string, DirectOtpValue> bindings
    )
    {
        if (callbackIdentity is null || lambda is not [T.Lambda, var position, object[] code]
            || code is not [T.Alternatives, var clauses])
            throw Unsupported(lambda);
        if (!expansions.Remove(lambda, out var site))
        {
            if (Compiler && caller.StartsWith('-'))
            {
                int suffix = caller.IndexOf(DirectOtpCompilerNames.LambdaSuffix, StringComparison.Ordinal);
                if (suffix < 1 && !Data)
                    suffix = caller.IndexOf(DirectOtpLibraryNames.AnonymousSuffix, StringComparison.Ordinal);
                if (suffix < 1 || !sites.Any(item => issued.Contains(item.Index)
                    && DirectOtpEmitter.Mfa(item.Name, item.Arity) == caller))
                    throw Unsupported(lambda);
                caller = caller[1..suffix];
            }
            site = sites.FirstOrDefault(item => item.ExpandedFrom is null && !issued.Contains(item.Index)
                && item.Name.StartsWith("-" + caller + "-", StringComparison.Ordinal));
        }
        if (site is null || !issued.Add(site.Index))
            throw Unsupported(lambda);
        var captures = Variables(clauses).Where(bindings.ContainsKey)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (Module == DirectOtpUtilityNames.Environment && site.Name is DirectOtpUtilityNames.RecursiveBinder or DirectOtpUtilityNames.RecursiveValue)
        {
            // The release make_fun3 instructions retain [F, Env] for the
            // binder and [F, Env, V] for the thunk stored under each key.
            if (site.Name == DirectOtpUtilityNames.RecursiveBinder
                ? captures is not [DirectOtpUtilityNames.OuterEnvironment, DirectOtpUtilityNames.Binder]
                : captures is not [DirectOtpUtilityNames.OuterEnvironment, DirectOtpUtilityNames.Binder, DirectOtpUtilityNames.BoundValue])
                throw Unsupported(lambda);
            (captures[0], captures[1]) = (captures[1], captures[0]);
        }
        int arity = site.Arity - site.Free;
        bool spawned = Compiler && !Data && Module == DirectOtpUtilityNames.NameServer
            && arity == 0 && site.Free == 1 && site.Name == DirectOtpUtilityNames.SpawnBody;
        if (site.Free != captures.Length || !spawned && arity is not (1 or 2) && (!Compiler || arity != 3))
            throw Unsupported(lambda);
        var extra = captures.Select(variable => new object[] { N.Variable, position, variable }).ToArray();
        var entries = new List<object>();
        foreach (object branch in P.Each(clauses))
        {
            if (branch is not object[] row || row is not [N.Clause, var line, var heads, var guards, var body]
                || P.Each(heads).Count() != arity || Variables(heads).Any(bindings.ContainsKey))
                throw Unsupported(branch);
            entries.Add(new object[] { N.Clause, line, P.From(P.Each(heads).Concat(extra)), guards, body });
        }
        object[] lifted = [N.Function, position, site.Name, (long)site.Arity, P.From(entries)];
        if (entries.Count == 0 || !functions.TryAdd(DirectOtpEmitter.Mfa(site.Name, site.Arity), lifted))
            throw Unsupported(lambda);
        Lifted.Add(lifted);

        return (site, captures);
    }
}
