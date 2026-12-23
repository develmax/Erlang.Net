namespace Erlang.Analysis;

public partial class AnalysisModule
{
    private sealed class FlowGraph
    {
        private const int IterationLimit = 32;
        internal readonly Dictionary<string, AnalysisModule> Modules = [];
        internal readonly Dictionary<Function, TypeSignature[]> Results = [];
        internal readonly Dictionary<Function, TypeSignature[]> Contracts = [];

        internal readonly HashSet<Function> External = [];

        internal void Import(PersistentLookupTable table)
        {
            var required = Modules.Values.SelectMany(m => m.Dependencies).ToHashSet();
            foreach (var module in table.Modules)
            {
                if (!required.Contains(module.Name) || Modules.ContainsKey(module.Name)) continue;
                foreach (var fn in module.Functions)
                {
                    var key = new Function(module.Name, fn.Name, fn.Arity);
                    Results[key] = fn.Inferred;
                    Contracts[key] = fn.Contracts;
                    External.Add(key);
                }
            }
        }

        internal void Solve()
        {
            // Seed known functions at no normal return. Unknown external calls
            // start at top instead. Only reschedule callers on summary changes.
            var callers = new Dictionary<string, HashSet<AnalysisModule>>();
            foreach (var doc in Modules.Values)
            {
                foreach (var fn in doc.functions)
                {
                    var key = new Function(doc.Module, (string)fn[2], Number(fn[3]));
                    Results[key] = doc.summaries?.GetValueOrDefault(key) ?? [];
                }
                foreach (var name in doc.Dependencies.Append(doc.Module))
                {
                    if (!callers.TryGetValue(name, out var set)) callers[name] = set = [];
                    set.Add(doc);
                }
                foreach (var (key, spec) in doc.specs)
                    Contracts[key] = doc.ReadSignatures(spec, true).ToArray();
            }
            var queue = new Queue<AnalysisModule>(Modules.Values.Reverse());
            var scheduled = queue.ToHashSet();
            var visits = new Dictionary<AnalysisModule, int>();
            while (queue.TryDequeue(out var doc))
            {
                scheduled.Remove(doc);
                if (doc.summaries != null) continue;
                int count = visits[doc] = visits.GetValueOrDefault(doc) + 1;
                if (count > IterationLimit + 1) continue;
                if (!doc.RunFlow(this, false, count > IterationLimit)) continue;
                foreach (var caller in callers[doc.Module])
                    if (scheduled.Add(caller)) queue.Enqueue(caller);
            }
            foreach (var doc in Modules.Values)
                doc.summaries ??= doc.functions.Select(f => new Function(doc.Module, (string)f[2], Number(f[3])))
                    .Distinct().ToDictionary(k => k, k => Results[k]);
        }
    }

    private readonly Dictionary<Function, TypeSignature[]> inferredTypes = [];
    // A document lives exactly as long as its source and transitive inputs.
    private Dictionary<Function, TypeSignature[]>? summaries;
    private FlowGraph? batch;

    internal PersistentLookupTable.Summary Snapshot(bool exports, string? input = null)
    {
        var entries = new List<PersistentLookupTable.Entry>();
        foreach (var (key, inferred) in (summaries ?? []).OrderBy(x => x.Key.Name, StringComparer.Ordinal).ThenBy(x => x.Key.Arity))
        {
            if (exports && !Exports.Contains(key)) continue;
            var contracts = specs.TryGetValue(key, out var spec) ? ReadSignatures(spec, true).ToArray() : [];
            entries.Add(new(
                key.Name,
                key.Arity,
                exports && contracts.Length > 0 ? [] : inferred,
                contracts
            ));
        }

        var aliases = new Dictionary<string, Shape>();
        var templates = new List<PersistentLookupTable.Alias>();
        if (exports)
        {
            foreach (var key in exportedTypes.OrderBy(k => k.Item1, StringComparer.Ordinal).ThenBy(k => k.Item2))
            {
                if (!aliasesByArity.TryGetValue(key, out var definition) || definition.Opaque) continue;
                remainingTypes = EvaluationBudget;
                var body = Bound(TypeOf(definition.Body, [], external: true));
                if (key.Item2 == 0) aliases[key.Item1] = body;
                else templates.Add(new(key.Item1, definition.Variables, body));
            }
        }

        return new(Module, entries.ToArray())
        {
            Aliases = aliases,
            Templates = templates.ToArray(),
            Callbacks = exports ? contracts.Keys.Except(optional).OrderBy(k => k.Name, StringComparer.Ordinal).ThenBy(k => k.Arity)
                .Select(k => new PersistentLookupTable.Entry(
                    k.Name,
                    k.Arity,
                    [],
                    ReadSignatures(contracts[k], true).ToArray()
                )).ToArray() : [],
            Input = input,
            Dependencies = exports ? [] : Dependencies.Order(StringComparer.Ordinal).ToArray()
        };
    }

    internal bool Restore(PersistentLookupTable.Summary prior)
    {
        var saved = prior.Functions.ToDictionary(x => new Function(Module, x.Name, x.Arity), x => x.Inferred);
        if (!saved.Keys.ToHashSet().SetEquals(functions.Select(f => new Function(Module, (string)f[2], Number(f[3])))))
            return false;
        summaries = saved;
        Dependencies.UnionWith(prior.Dependencies);

        return true;
    }

    private FlowGraph ResolveGraph(IAnalysisWorkspace workspace)
    {
        var graph = new FlowGraph();
        var pending = new Queue<AnalysisModule>();
        if (workspace.Batch)
        {
            foreach (var doc in workspace.Sources())
            {
                graph.Modules.Add(doc.Module, doc);
                doc.batch = graph;
                pending.Enqueue(doc);
            }
        }
        else
        {
            pending.Enqueue(this);
            graph.Modules[Module] = this;
        }
        while (pending.TryDequeue(out var doc))
        {
            doc.typeWorkspace = workspace;
            doc.Prepare(workspace);
            if (doc.incomplete || !doc.parsed) continue;
            foreach (var (key, spec) in doc.specs) doc.signatures[key] = doc.ReadSignatures(spec).ToArray();
            foreach (var name in doc.expandedCalls.Select(x => x.Function.Module).Concat(doc.Imports.Values).Distinct())
            {
                if (name == doc.Module) continue;
                doc.Dependencies.Add(name);
                if (graph.Modules.ContainsKey(name)) continue;
                var candidates = workspace.Modules(name).Take(2).ToArray();
                if (candidates.Length != 1) continue;
                graph.Modules[name] = candidates[0];
                pending.Enqueue(candidates[0]);
            }
        }

        graph.Import(workspace.ReferencesFor(this));

        return graph;
    }

    private Shape Call(Function key, Shape[] args, object position)
    {
        if (args.Any(x => x.Kind == "none")) return Bottom;
        if (key.Module == "lists" && SequenceCall(key.Name, args, position) is { } sequence) return sequence;
        bool local = key.Module == Module;
        if (flow == null) return Unknown;
        if (!local && !flow.External.Contains(key) && (!flow.Modules.TryGetValue(key.Module, out var owner) || !owner.Exports.Contains(key)))
            return key.Module == "erlang" ? Builtin(key, args, position) : Unknown;
        var contracts = local && specs.ContainsKey(key)
            ? signatures.GetValueOrDefault(key, [])
            : flow.Contracts.GetValueOrDefault(key, []);

        if (contracts.Length > 0) return ApplySignatures(
            key,
            contracts,
            args,
            position,
            true
        );
        if (!flow.Results.TryGetValue(key, out var choices))
            return local && !definitions.Contains(key) ? Builtin(key, args, position) : Unknown;
        if (choices.Length == 0) return Bottom;

        return ApplySignatures(
            key,
            choices,
            args,
            position,
            false
        );
    }

    private Shape Builtin(Function key, Shape[] args, object position)
    {
        if (args.Length == 1)
        {
            var required = key.Name switch
            {
                "hd" or "tl" or "length" or "list_to_tuple" => "list",
                "tuple_size" or "tuple_to_list" => "tuple",
                "map_size" => "map",
                "atom_to_list" => "atom",
                "integer_to_list" => "integer",
                "trunc" or "round" => "number",
                _ => "term"
            };
            if (Disjoint(args[0], new(required)) || key.Name is "hd" or "tl" && args[0].Kind == "list" && args[0].Value == "[]")
            {
                Warn(position, "impossible-call", $"erlang:{key.Label} cannot accept {args[0]}.");

                return Bottom;
            }
            if (key.Name == "hd" && args[0].Parts.Length == 1 && args[0].Kind == "list") return args[0].Parts[0];
        }
        if (key.Name == "element" && args is [var index, var tuple] && index.Kind == "integer" &&
            int.TryParse(index.Value, out int n) && tuple.Kind == "tuple" && tuple.Value != null)
        {
            if (n > 0 && n <= tuple.Parts.Length) return tuple.Parts[n - 1];
            Warn(position, "impossible-call", $"Tuple of arity {tuple.Parts.Length} has no element {n}.");

            return Bottom;
        }

        return BuiltinResult(key);
    }

    private static Shape BuiltinResult(Function key) => (key.Name, key.Arity) switch
    {
        ("throw" or "exit" or "error", 1) or ("error", 2 or 3) => Bottom,
        ("length" or "byte_size" or "bit_size" or "tuple_size" or "map_size" or "trunc" or "round", 1) => new("integer"),
        ("self", 0) => new("pid"),
        ("make_ref", 0) => new("reference"),
        ("atom_to_list" or "integer_to_list" or "tuple_to_list", 1) => new("list"),
        ("list_to_binary" or "term_to_binary", 1) => new("binary"),
        _ => Unknown
    };

    private bool RunFlow(FlowGraph graph, bool diagnostics, bool widen = false)
    {
        flow = graph;
        checking = diagnostics;
        bool changed = false;
        foreach (var fn in functions)
        {
            remainingTypes = EvaluationBudget;
            lambdaOrdinal = 0;
            var key = new Function(Module, (string)fn[2], Number(fn[3]));
            var declared = diagnostics ? signatures.GetValueOrDefault(key, []) : [];
            var inferred = new List<TypeSignature>();
            foreach (var clause in Items(fn[4]).OfType<object[]>())
            {
                var env = new Dictionary<string, Shape>();
                var patterns = Items(clause[2]).ToArray();
                if (diagnostics)
                    foreach (var pattern in patterns) BindPattern(pattern, Unknown, env);
                else SeedParameters(patterns, env, "P");
                if (!Guards(clause[3], env))
                {
                    Warn(clause[1], "impossible-guard", "Contradictory guards exclude this clause.");
                    continue;
                }
                var domain = patterns.Select(p => Pattern(p, env)).ToArray();
                var contracts = declared.Where(s => !s.Arguments.Zip(domain).Any(p => Disjoint(p.First, p.Second))).ToArray();
                if (diagnostics && contracts.Length > 0)
                {
                    for (int i = 0; i < patterns.Length; i++)
                        BindPattern(patterns[i], Join(contracts.Select(s => s.Arguments[i])), env);
                }
                var result = Bound(Sequence(clause[4], env));
                if (diagnostics && contracts.Length > 0 && contracts.All(x => x.Result.Kind == "none" ? result.Kind is not ("none" or "term") : Disjoint(x.Result, result)))
                    Warn(
                        ((object[])Items(clause[4]).Last())[1],
                        "return-type",
                        $"{key.Label} returns {result}, expected {string.Join(" | ", contracts.Select(s => s.Result))}."
                    );
                if (widen || incomplete || remainingTypes <= 0)
                {
                    inferred.Clear();
                    inferred.Add(new(Enumerable.Repeat(Unknown, key.Arity).ToArray(), Unknown));
                    break;
                }
                int identity = -1;
                if (Items(clause[4]).Last() is object[] last && last is ["var", _, string name])
                    identity = Array.FindIndex(patterns, p => p is object[] v && v is ["var", _, string arg] && arg == name);
                inferred.Add(new(patterns.Select(p => Bound(Pattern(p, env))).ToArray(), result, identity) { Relations = Relations(patterns, clause[3]) });
            }
            if (diagnostics)
            {
                if (remainingTypes <= 0) Warn(fn[1], "analysis", $"Analysis budget exhausted for {key.Label}.");
                foreach (var spec in declared)
                    if (inferred.Count > 0 && inferred.All(i => i.Arguments.Zip(spec.Arguments).Any(p => Disjoint(p.First, p.Second))))
                        Warn(fn[1], "contract-domain", $"No clause of {key.Label} accepts the declared arguments.");
                continue;
            }
            var old = graph.Results[key];
            if (old.Length == inferred.Count && old.Zip(inferred).All(p => p.First.Identity == p.Second.Identity && p.First.Relations.SequenceEqual(p.Second.Relations) && Same(p.First.Result, p.Second.Result) &&
                p.First.Arguments.Zip(p.Second.Arguments).All(a => Same(a.First, a.Second)))) continue;
            graph.Results[key] = inferred.ToArray();
            changed = true;
        }
        if (diagnostics)
            foreach (var (key, types) in graph.Results)
                if (key.Module == Module || Dependencies.Contains(key.Module) && (graph.External.Contains(key) || graph.Modules[key.Module].Exports.Contains(key)))
                    inferredTypes[key] = graph.Contracts.GetValueOrDefault(key) is { Length: > 0 } declaredTypes ? declaredTypes : types;
        flow = null;
        checking = false;

        return changed;
    }
}
