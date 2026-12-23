using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    private sealed record Shape(string Kind, string? Value = null, params Shape[] Parts)
    {
        public override string ToString() => Kind switch
        {
            "tuple" when Value != null => "{" + string.Join(", ", Parts.AsEnumerable()) + "}",
            "union" => string.Join(" | ", Parts.AsEnumerable()),
            "list" when Parts.Length > 0 => $"[{Parts[0]}]",
            _ => Value ?? Kind + "()"
        };
    }

    private sealed record TypeSignature(Shape[] Arguments, Shape Result);
    private static readonly Shape Unknown = new("term");
    private readonly Dictionary<(string, int), (object Body, string[] Variables, bool Opaque)> aliasesByArity = [];
    private readonly Dictionary<Function, TypeSignature[]> signatures = [];
    private readonly Dictionary<int, Shape> variableTypes = [];
    private int remainingTypes = 10000;
    private readonly HashSet<(string, int)> exportedTypes = [];
    private Workspace? typeWorkspace;

    private void RegisterType(object[] alias, bool opaque)
    {
        if (alias is not [string name, var body, var parameters]) return;
        var names = Each(parameters).OfType<object[]>().Select(x => (string)x[2]).ToArray();
        aliasesByArity[(name, names.Length)] = (body, names, opaque);
    }

    private Shape TypeOf(
        object node,
        Dictionary<string, Shape> environment,
        int depth = 0,
        bool external = false
    )
    {
        if (depth > 18 || --remainingTypes < 0 || node is not object[] type) return Unknown;

        Shape Resolve(object x) => TypeOf(
            x,
            environment,
            depth + 1,
            external
        );
        switch (type)
        {
            case ["ann_type", _, var annotations]:
                return Resolve(Each(annotations).Last());
            case ["var", _, string variable]:
                return environment.GetValueOrDefault(variable, Unknown);
            case ["atom", _, string literal]:
                return new("atom", literal);
            case ["integer", _, var integer]:
                return new("integer", integer.ToString());
            case ["remote_type", _, var reference]:
                if (Each(reference).ToArray() is [object[] owner, object[] member, var arguments] &&
                    owner is ["atom", _, string module] && member is ["atom", _, string remote] && typeWorkspace != null)
                {
                    Dependencies.Add(module);
                    var modules = typeWorkspace.Modules(module).Take(2).ToArray();
                    var args = Each(arguments).Select(Resolve).ToArray();
                    if (modules.Length != 1 || !modules[0].exportedTypes.Contains((remote, args.Length))) return Unknown;
                    if (!modules[0].aliasesByArity.TryGetValue((remote, args.Length), out var found) || found.Opaque) return Unknown;

                    return modules[0].TypeOf(
                        found.Body,
                        found.Variables.Zip(args).ToDictionary(x => x.First, x => x.Second),
                        depth + 1,
                        true
                    );
                }

                return Unknown;
            case ["user_type", _, string name, var values]:
                var actual = Each(values).Select(Resolve).ToArray();
                if (!aliasesByArity.TryGetValue((name, actual.Length), out var alias)) return Unknown;
                if (external && alias.Opaque) return Unknown;

                return TypeOf(
                    alias.Body,
                    alias.Variables.Zip(actual).ToDictionary(x => x.First, x => x.Second),
                    depth + 1,
                    external
                );
            case ["type", _, string kind, var items]:
                if (kind is "term" or "any" or "dynamic" or "none" or "no_return") return Unknown;
                if (kind is "tuple" or "union" or "list" or "nonempty_list")
                {
                    if (items is "any") return new(kind);
                    var parts = Each(items).Select(Resolve).ToArray();

                    return new(kind == "nonempty_list" ? "list" : kind, kind == "tuple" ? "" : null, parts);
                }
                if (kind == "binary" && items is Link) return Unknown;
                if (kind is "integer" or "atom" or "number" or "float" or "binary" or "boolean" or "map" or "pid" or "reference" or "port" or "fun")
                    return new(kind);
                if (kind is "pos_integer" or "neg_integer" or "non_neg_integer" or "byte" or "char") return new("integer");
                if (kind is "string" or "nonempty_string" or "nil") return new("list");
                break;
        }

        return Unknown;
    }

    private IEnumerable<TypeSignature> ReadSignatures(object clauses, bool external = false)
    {
        remainingTypes = 10000;
        foreach (var form in Each(clauses).OfType<object[]>())
        {
            var item = form;
            if (item is ["type", _, "bounded_fun", var bounds])
                item = (object[])Each(bounds).First();
            if (item is not ["type", _, "fun", var list]) continue;
            var parts = Each(list).ToArray();
            if (parts.Length != 2 || parts[0] is not object[] product || product is not ["type", _, "product", var args]) continue;
            yield return new(Each(args).Select(x => TypeOf(
                x,
                [],
                0,
                external
            )).ToArray(), TypeOf(
                parts[1],
                [],
                0,
                external
            ));
        }
    }

    // Only flag disjoint shapes. Unknown, recursive and remote types are conservative.
    private static bool Disjoint(Shape a, Shape b)
    {
        if (a.Kind == "term" || b.Kind == "term") return false;
        if (a.Kind == "union") return a.Parts.All(x => Disjoint(x, b));
        if (b.Kind == "union") return b.Parts.All(x => Disjoint(a, x));
        if (a.Kind == "boolean" && b.Kind == "atom") return b.Value != null && b.Value is not ("true" or "false");
        if (b.Kind == "boolean" && a.Kind == "atom") return Disjoint(b, a);
        if (a.Kind == "number" && b.Kind is "integer" or "float" || b.Kind == "number" && a.Kind is "integer" or "float") return false;
        if (a.Kind != b.Kind) return true;
        if (a.Kind == "list" && a.Parts.Length == 1 && b.Parts.Length == 1 && (a.Value == "+" || b.Value == "+"))
            return Disjoint(a.Parts[0], b.Parts[0]);
        if (a.Kind == "list") return false;
        if (a.Kind == "tuple" && a.Value != null && b.Value != null)
            return a.Parts.Length != b.Parts.Length || a.Parts.Zip(b.Parts).Any(x => Disjoint(x.First, x.Second));

        return a.Value != null && b.Value != null && a.Value != b.Value;
    }

    private void CheckContract(Function key, Document provider, object clauses)
    {
        var expected = provider.ReadSignatures(clauses, true).ToArray();
        if (expected.Length == 0) return;
        if (!specs.TryGetValue(key, out var declared))
        {
            signatures.TryAdd(key, expected);

            return;
        }
        var symbol = Symbols.FirstOrDefault(x => x.Key == key && x.Definition);
        if (symbol != null && ReadSignatures(declared).All(s => expected.All(e =>
            Disjoint(s.Result, e.Result) || s.Arguments.Zip(e.Arguments).Any(pair => Disjoint(pair.First, pair.Second)))))
            Report(
                symbol.Start,
                "callback-type",
                $"Spec for {key.Label} conflicts with {provider.Module} callback.",
                2
            );
    }

    private void CheckTypes(Workspace workspace)
    {
        typeWorkspace = workspace;
        foreach (var (key, clauses) in specs) signatures[key] = ReadSignatures(clauses).ToArray();
        foreach (var key in expandedCalls.Select(x => x.Function).Where(x => x.Module != Module).Distinct())
        {
            Dependencies.Add(key.Module);
            var owners = workspace.Modules(key.Module).Take(2).ToArray();
            if (owners.Length != 1 || !owners[0].Exports.Contains(key) || !owners[0].specs.TryGetValue(key, out var clauses)) continue;
            signatures[key] = owners[0].ReadSignatures(clauses, true).ToArray();
        }
        remainingTypes = 10000;
        foreach (var fn in functions)
        {
            var key = new Function(Module, (string)fn[2], Number(fn[3]));
            var declared = signatures.GetValueOrDefault(key, []);
            foreach (var clause in Each(fn[4]).OfType<object[]>())
            {
                var env = new Dictionary<string, Shape>();
                if (declared.Length == 1)
                    foreach (var pair in Each(clause[2]).Zip(declared[0].Arguments))
                        BindPattern(pair.First, pair.Second, env);
                var body = Each(clause[4]).OfType<object[]>().ToArray();
                foreach (var expr in body)
                {
                    var shape = Infer(expr, env);
                    if (expr == body.Last() && declared.Length > 0 && declared.All(x => Disjoint(x.Result, shape)))
                        Report(
                            SourceOffset(expr[1]),
                            "return-type",
                            $"{key.Label} returns {shape}, expected {string.Join(" | ", declared.Select(s => s.Result))}.",
                            2
                        );
                }
            }
        }
    }

    private void BindPattern(object node, Shape shape, Dictionary<string, Shape> env)
    {
        if (node is not object[] term) return;
        if (term is ["var", var loc, string name] && name != "_")
        {
            env[name] = shape;
            variableTypes[SourceOffset(loc)] = shape;
        }
        if (term is ["tuple", _, var fields] && shape.Kind == "tuple")
            foreach (var pair in Each(fields).Zip(shape.Parts)) BindPattern(pair.First, pair.Second, env);
    }

    private Shape Infer(object[] expr, Dictionary<string, Shape> env)
    {
        if (--remainingTypes < 0) return Unknown;
        switch (expr)
        {
            case ["atom" or "integer", _, _]:
                return TypeOf(expr, env);
            case ["float", _, _]: return new("float");
            case ["op", _, string op, object[] a, object[] b]:
                var lhs = Infer(a, env);
                var rhs = Infer(b, env);
                if (op is "==" or "=:=" or "/=" or "=/=" or "<" or "=<" or ">" or ">=") return new("boolean");
                if (op is "div" or "rem" or "band" or "bor" or "bxor" or "bsl" or "bsr") return new("integer");
                if (op == "/") return new("float");
                if (op is "+" or "-" or "*")
                    return new(lhs.Kind == "integer" && rhs.Kind == "integer" ? "integer" : "number");

                return Unknown;
            case ["cons", _, object[] head, object[] tail]:
                var first = Infer(head, env);
                if (tail[0] is "nil") return new("list", "+", first);

                return tail[0] is "cons" ? new("list") : Unknown;
            case ["bin", _, var elements]:
                return Each(elements).OfType<object[]>().All(e => e.Length == 5 && e[3] is "default" && e[4] is "default")
                    ? new("binary") : Unknown;
            case ["case", _, object[] input, var cases]:
                Infer(input, env);

                return BranchType(cases, env);
            case ["if" or "receive", _, var alternatives]:
                return BranchType(alternatives, env);
            case ["nil", _] or ["string", _, _] or ["lc", _, _, _]: return new("list");
            case ["map", _, ..]: return new("map");
            case ["fun", _, _]: return new("fun");
            case ["var", var loc, string name]:
                return variableTypes[SourceOffset(loc)] = env.GetValueOrDefault(name, Unknown);
            case ["tuple", _, var fields]:
                return new("tuple", "", Each(fields).OfType<object[]>().Select(x => Infer(x, env)).ToArray());
            case ["match", _, var pattern, object[] right]:
                var shape = Infer(right, env);
                BindPattern(pattern, shape, env);

                return shape;
            case ["call", var pos, object[] target, var args]:
                string module = Module;
                if (target is ["remote", _, object[] owner, object[] remote] && owner is ["atom", _, string nameOfModule])
                {
                    module = nameOfModule;
                    target = remote;
                }
                if (target is not ["atom", _, string called]) break;
                var actual = Each(args).OfType<object[]>().Select(x => Infer(x, env)).ToArray();
                var key = new Function(module, called, actual.Length);
                if (signatures.TryGetValue(key, out var choices) && choices.Length > 0)
                {
                    var matches = choices.Where(s => !s.Arguments.Zip(actual).Any(p => Disjoint(p.First, p.Second))).ToArray();
                    if (matches.Length == 0)
                        Report(
                            SourceOffset(pos),
                            "argument-type",
                            $"Arguments do not match any spec for {key.Label}.",
                            2
                        );
                    if (matches.Length == 1) return matches[0].Result;
                }
                break;
        }

        return Unknown;
    }

    private Shape BranchType(object alternatives, Dictionary<string, Shape> environment)
    {
        var options = new List<Shape>();
        foreach (var clause in Each(alternatives).OfType<object[]>())
        {
            var local = new Dictionary<string, Shape>(environment);
            var result = Unknown;
            foreach (var term in Each(clause[4]).OfType<object[]>()) result = Infer(term, local);
            options.Add(result);
        }

        return options.Count == 0 ? Unknown : new("union", null, options.ToArray());
    }

    private string DescribeTypes(Function key)
    {
        if (!signatures.TryGetValue(key, out var choices)) return "";

        return string.Concat(choices.Select(s => $"\n{key.Name}({string.Join(", ", s.Arguments.AsEnumerable())}) -> {s.Result}"));
    }
}
