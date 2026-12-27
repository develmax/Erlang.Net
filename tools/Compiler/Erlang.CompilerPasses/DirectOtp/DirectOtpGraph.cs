using System.Text.Json.Serialization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;

// The linked profile admits only acyclic local value computations and
// statically named calls to the selected supervisor. Each local function is
// emitted exactly once. The graph closes before any output is written.
internal sealed class DirectOtpGraph
{
    internal enum Kind
    {
        Local,
        Tail,
        Branch
    }

    internal sealed record Closure(
        string[] RequiredModules,
        string[] CallbackEntries,
        DirectOtpEmitter.Function[] PrivateFunctions,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string[]? InlineDeclarations = null
    );

    private readonly string module;
    internal string Module => module;
    private readonly HashSet<string> exports;
    private readonly HashSet<string> imports;
    private readonly Dictionary<string, Kind> kinds = new(StringComparer.Ordinal);
    private readonly SortedSet<string> callbacks = new(StringComparer.Ordinal);

    internal DirectOtpGraph(DirectOtpSource source)
    {
        module = source.Input.Module;
        imports = source.Input.Imports.Where(call => !call.StartsWith(N.MetadataCall, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        exports = source.Input.Exports.ToHashSet(StringComparer.Ordinal);
        foreach (var function in source.Functions)
        {
            string key = DirectOtpEmitter.Mfa((string)function[2], (long)function[3]);
            var modes = P.Each(function[4]).Cast<object[]>().Select(clause => Mode(P.Each(clause[4]).Last())).Distinct().ToArray();
            if (modes.Length != 1 || modes[0] != Kind.Local && !exports.Contains(key) || !kinds.TryAdd(key, modes[0]))
                throw new InvalidDataException(D.Exports + key);
        }
    }

    private static Kind Mode(object expression) => expression switch
    {
        object[] { Length: 4 } node when node is [N.Call, _, object[] target, _]
            && target is [N.Remote, _, _, _] => Kind.Tail,
        object[] { Length: 4 } node when node[0] is N.Case => Kind.Branch,
        _ => Kind.Local
    };

    internal Kind Mode(string mfa) => kinds[mfa];

    internal bool Exported(string mfa) => exports.Contains(mfa);

    internal string Local(string function, int arity)
    {
        string key = DirectOtpEmitter.Mfa(function, arity);
        if (!kinds.TryGetValue(key, out var mode) || mode != Kind.Local)
            throw new InvalidDataException(D.Unsupported + key);

        return module + ":" + key;
    }

    internal string Remote(string function, object[] args)
    {
        string key = N.Supervisor + ":" + DirectOtpEmitter.Mfa(function, args.Length);
        if (!imports.Contains(key))
            throw new InvalidDataException(D.Unsupported + key);
        switch (function)
        {
            case N.StartLink when args.Length is 2 or 3:
                if (args[^2] is not object[] callback || callback is not [N.Literal, _, string target]
                    || target.Length == 0 || target.Any(ch => ch != '_' && !char.IsAsciiLetterOrDigit(ch)))
                    throw DirectOtpClause.Unsupported(args[^2]);
                callbacks.Add(target + ":" + N.Init);
                break;
            case N.StartChild when args.Length == 2:
                break;
            default:
                throw new InvalidDataException(D.Unsupported + key);
        }

        return key;
    }

    internal Closure Validate(DirectOtpEmitter.Function[] graph)
    {
        if (imports.Count == 0 || !imports.SetEquals(graph.SelectMany(item => item.RegistryCalls)))
            throw new InvalidDataException(D.Exports + module);
        var map = graph.ToDictionary(item => item.Mfa, StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string prefix = module + ":";

        void Visit(string key)
        {
            if (visited.Contains(key))
                return;
            if (!visiting.Add(key))
                throw new InvalidDataException(D.Unsupported + key);
            foreach (string call in map[key].SourceCalls)
            {
                if (call.StartsWith(prefix, StringComparison.Ordinal))
                    Visit(call[prefix.Length..]);
            }
            visiting.Remove(key);
            visited.Add(key);
        }

        foreach (var entry in exports)
            Visit(entry);
        if (visited.Count != map.Count)
            throw new InvalidDataException(D.Exports + module);
        var dependencies = callbacks.Select(callback => callback.Split(':')[0]).Append(N.Supervisor)
            .Where(name => name != module).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var privateBodies = graph.Where(function => !Exported(function.Mfa)).ToArray();

        return new Closure(dependencies, callbacks.ToArray(), privateBodies);
    }
}
