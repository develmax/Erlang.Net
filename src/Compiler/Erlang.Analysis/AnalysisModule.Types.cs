namespace Erlang.Analysis;

public partial class AnalysisModule
{
    public sealed record Shape(string Kind, string? Value = null, params Shape[] Parts)
    {
        public override string ToString() => Kind switch
        {
            "param" when Parts.Length == 1 => Parts[0].ToString(),
            "fun" when Parts.Length > 0 => $"fun(({string.Join(", ", Parts.SkipLast(1))}) -> {Parts[^1]})",
            "invoke" when Parts.Length > 0 => $"{Parts[0]}({string.Join(", ", Parts.Skip(1))})",
            "item" when Parts.Length > 0 => $"element({Parts[0]})",
            "numeric" => "number()",
            "sequence" => $"lists:{Value}(...)",
            "map" when Value != null => "#{" + string.Join(", ", Parts.AsEnumerable()) + "}",
            "optional" when Parts.Length > 0 => $"{Value} => {Parts[0]}",
            "binary" when Value != null => $"<<_:{Size(this).Base}, _:_*{Size(this).Unit}>>",
            "field" when Parts.Length > 0 => $"{Value} := {Parts[0]}",
            "tuple" when Value != null => "{" + string.Join(", ", Parts.AsEnumerable()) + "}",
            "union" => string.Join(" | ", Parts.AsEnumerable()),
            "list" when Parts.Length > 0 => $"[{Parts[0]}]",
            _ => Value ?? Kind + "()"
        };
    }

    public sealed record Relation(int Left, string Operator, int Right);
    public sealed record TypeSignature(Shape[] Arguments, Shape Result, int Identity = -1)
    {
        public Relation[] Relations { get; init; } = [];
    }
    private static readonly Shape Unknown = new("term");
    private readonly Dictionary<(string, int), (object Body, string[] Variables, bool Opaque)> aliasesByArity = [];
    private readonly Dictionary<Function, TypeSignature[]> signatures = [];
    internal readonly Dictionary<int, Shape> variableTypes = [];
    private int remainingTypes = 10000;
    internal readonly HashSet<(string, int)> exportedTypes = [];
    private IAnalysisWorkspace? typeWorkspace;

    internal void RegisterType(object[] alias, bool opaque)
    {
        if (alias is not [string name, var body, var parameters]) return;
        var names = Items(parameters).OfType<object[]>().Select(x => (string)x[2]).ToArray();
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
                return Resolve(Items(annotations).Last());
            case ["var", _, string variable]:
                return variable == "_" ? Unknown : environment.GetValueOrDefault(variable, new Shape("param", variable));
            case ["atom", _, string literal]:
                return new("atom", literal);
            case ["op", _, "-", object[] negative] when negative is ["integer", _, var magnitude]:
                return new("integer", "-" + magnitude);
            case ["integer", _, var integer]:
                return new("integer", integer.ToString());
            case ["remote_type", _, var reference]:
                if (Items(reference).ToArray() is [object[] owner, object[] member, var arguments] &&
                    owner is ["atom", _, string module] && member is ["atom", _, string remote] && typeWorkspace != null)
                {
                    Dependencies.Add(module);
                    var modules = typeWorkspace.Modules(module).Take(2).ToArray();
                    var args = Items(arguments).Select(Resolve).ToArray();
                    if (modules.Length == 0)
                    {
                        var summary = typeWorkspace.ReferencesFor(this).Modules.FirstOrDefault(m => m.Name == module);
                        if (args.Length == 0) return summary?.Aliases.GetValueOrDefault(remote) ?? Unknown;
                        var template = summary?.Templates.FirstOrDefault(t => t.Name == remote && t.Parameters.Length == args.Length);

                        return template == null ? Unknown : Substitute(template.Body,
                            template.Parameters.Zip(args).ToDictionary(x => x.First, x => x.Second));
                    }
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
                var actual = Items(values).Select(Resolve).ToArray();
                if (!aliasesByArity.TryGetValue((name, actual.Length), out var alias)) return Unknown;
                if (external && alias.Opaque) return Unknown;

                return TypeOf(
                    alias.Body,
                    alias.Variables.Zip(actual).ToDictionary(x => x.First, x => x.Second),
                    depth + 1,
                    external
                );
            case ["type", _, string kind, var items]:
                if (kind == "fun" && items is not string && Items(items).ToArray() is [object[] inputs, var output] &&
                    inputs is ["type", _, "product", var argumentsOfFun])
                    return new("fun", null, Items(argumentsOfFun).Select(Resolve).Append(Resolve(output)).ToArray());
                if (kind is "none" or "no_return") return Bottom;
                if (kind is "term" or "any" or "dynamic") return Unknown;
                if (kind is "tuple" or "union" or "list" or "nonempty_list")
                {
                    if (items is "any") return new(kind);
                    var parts = Items(items).Select(Resolve).ToArray();

                    return new(kind == "nonempty_list" ? "list" : kind, kind == "tuple" ? "" : null, parts);
                }
                if (kind == "range" && Items(items).ToArray() is [var from, var to])
                    return new Interval(Limits(Resolve(from)).Low, Limits(Resolve(to)).High).ToShape();
                if (kind == "record" && Items(items).FirstOrDefault() is object[] tag && tag is ["atom", _, string recordName])
                    return RecordShape(
                        recordName,
                        Items(items).Skip(1).ToList(),
                        x => Resolve(x),
                        contract: true
                    );
                if (kind == "map" && items is not string) return MapShape(
                    items,
                    x => Resolve(x),
                    new("map", Items(items).Any() ? "" : "closed"),
                    true
                );
                if (kind == "bitstring") return Bits(0, 1);
                if (kind == "binary" && items is not string && Items(items).ToArray() is [var baseSize, var unit] &&
                    long.TryParse(Resolve(baseSize).Value, out var length) && long.TryParse(Resolve(unit).Value, out var stride))
                    return Bits(length, stride);
                if (kind is "integer" or "atom" or "number" or "float" or "binary" or "boolean" or "map" or "pid" or "reference" or "port" or "fun")
                    return new(kind);
                if (kind is "pos_integer" or "neg_integer" or "non_neg_integer" or "byte" or "char")
                    return new("integer", kind switch
                    {
                        "pos_integer" => "1..",
                        "neg_integer" => "..-1",
                        "byte" => "0..255",
                        "char" => "0..1114111",
                        _ => "0.."
                    });
                if (kind is "string" or "nonempty_string" or "nil") return new("list");
                break;
        }

        return Unknown;
    }

    private IEnumerable<TypeSignature> ReadSignatures(object clauses, bool external = false)
    {
        remainingTypes = 10000;
        foreach (var form in Items(clauses).OfType<object[]>())
        {
            var item = form;
            var constraints = new Dictionary<string, Shape>();
            if (item is ["type", _, "bounded_fun", var bounds] &&
                Items(bounds).ToArray() is [object[] function, var conditions])
            {
                item = function;
                foreach (var condition in Items(conditions).OfType<object[]>())
                    if (condition is ["type", _, "constraint", var pair] &&
                        Items(pair).ToArray() is [object[] op, var relation] && op is ["atom", _, "is_subtype"] &&
                        Items(relation).ToArray() is [object[] parameter, var type] && parameter is ["var", _, string name])
                    {
                        var bound = TypeOf(
                            type,
                            constraints,
                            0,
                            external
                        );
                        constraints[name] = bound.Kind is "list" or "tuple" or "fun" or "param" ? bound : new("param", name, bound);
                    }
            }
            if (item is not ["type", _, "fun", var list]) continue;
            var parts = Items(list).ToArray();
            if (parts.Length != 2 || parts[0] is not object[] product || product is not ["type", _, "product", var args]) continue;
            yield return new(Items(args).Select(x => TypeOf(
                x,
                constraints,
                0,
                external
            )).ToArray(), TypeOf(
                parts[1],
                constraints,
                0,
                external
            ));
        }
    }

    // Only flag disjoint shapes. Unknown, recursive and remote types are conservative.
    private static bool ContainsParameter(Shape value) => value.Kind == "param" || value.Parts.Any(ContainsParameter);

    private static bool Disjoint(Shape a, Shape b)
    {
        if (a.Kind == "param") return Disjoint(a.Parts.FirstOrDefault() ?? Unknown, b);
        if (b.Kind == "param") return Disjoint(a, b.Parts.FirstOrDefault() ?? Unknown);
        if (a.Kind is "invoke" or "item" or "sequence" || b.Kind is "invoke" or "item" or "sequence") return false;
        if (a.Kind == "numeric") return Disjoint(new("number"), b);
        if (b.Kind == "numeric") return Disjoint(a, new("number"));
        if (a.Kind == "fun" && b.Kind == "fun")
            return a.Parts.Length > 0 && b.Parts.Length > 0 &&
                (a.Parts.Length != b.Parts.Length || a.Parts.Zip(b.Parts).Any(p => Disjoint(p.First, p.Second)));
        if (a.Kind == "none" || b.Kind == "none") return false;
        if (a.Kind == "term" || b.Kind == "term") return false;
        if (a.Kind == "union") return a.Parts.All(x => Disjoint(x, b));
        if (b.Kind == "union") return b.Parts.All(x => Disjoint(a, x));
        if (a.Kind == "boolean" && b.Kind == "atom") return b.Value != null && b.Value is not ("true" or "false");
        if (b.Kind == "boolean" && a.Kind == "atom") return Disjoint(b, a);
        if (a.Kind == "number" && b.Kind is "integer" or "float" || b.Kind == "number" && a.Kind is "integer" or "float") return false;
        if (a.Kind != b.Kind) return true;
        if (a.Kind == "list" && a.Parts.Length == 1 && b.Parts.Length == 1 && (a.Value == "+" || b.Value == "+"))
            return Disjoint(a.Parts[0], b.Parts[0]);
        if (a.Kind == "list") return a.Value == "[]" && b.Value == "+" || b.Value == "[]" && a.Value == "+";
        if (a.Kind == "map") return ConflictingFields(a, b) || ConflictingFields(b, a);
        if (a.Kind == "integer") return Limits(a).Intersect(Limits(b)).ToShape().Kind == "none";
        if (a.Kind == "binary") return DifferentSizes(a, b);
        if (a.Kind == "tuple" && a.Value != null && b.Value != null)
            return a.Parts.Length != b.Parts.Length || a.Parts.Zip(b.Parts).Any(x => Disjoint(x.First, x.Second));

        return a.Value != null && b.Value != null && a.Value != b.Value;
    }

    internal void CheckContract(Function key, AnalysisModule provider, object clauses)
    {
        CheckContract(key, provider.Module, provider.ReadSignatures(clauses, true).ToArray());
    }

    internal void CheckContract(Function key, string module, TypeSignature[] expected)
    {
        if (expected.Length == 0) return;
        if (!specs.TryGetValue(key, out var declared))
        {
            signatures.TryAdd(key, expected);

            return;
        }
        var symbol = Definition(key);
        if (symbol != null && ReadSignatures(declared).All(s => expected.All(e =>
            Disjoint(s.Result, e.Result) || s.Arguments.Zip(e.Arguments).Any(pair => Disjoint(pair.First, pair.Second)))))
            Report(
                symbol.Value,
                "callback-type",
                $"Spec for {key.Label} conflicts with {module} callback.",
                2
            );
    }

    internal void CheckTypes(IAnalysisWorkspace workspace)
    {
        var graph = batch;
        if (graph == null)
        {
            graph = ResolveGraph(workspace);
            graph.Solve();
        }
        RunFlow(graph, true);
    }

    private void BindPattern(object node, Shape shape, Dictionary<string, Shape> env)
    {
        if (node is not object[] term) return;
        if (term is ["var", var loc, string name] && name != "_")
        {
            env[name] = shape = Narrow(env.GetValueOrDefault(name, Unknown), shape);
            if (checking) variableTypes[SourceOffset(loc)] = shape;
        }
        if (term is ["cons", _, var head, var tail] && shape.Kind == "list")
        {
            BindPattern(head, shape.Parts.FirstOrDefault() ?? Unknown, env);
            BindPattern(tail, new("list", null, shape.Parts), env);
        }
        if (term is ["bin", _, var segments]) BinaryShape(
            segments,
            env,
            true,
            true
        );
        if (term is ["record", _, string tag, var assignments])
            foreach (var f in Items(assignments).OfType<object[]>())
                if (f is ["record_field", _, object[] keyNode, var target] && keyNode is ["atom", _, string label])
                {
                    var slot = FieldIndex(tag, label);
                    BindPattern(target, shape.Kind == "tuple" && slot > 0 && slot < shape.Parts.Length ? shape.Parts[slot] : Unknown, env);
                }
        if (term is ["map", _, var entries])
        {
            foreach (var entry in Items(entries).OfType<object[]>())
                if (entry is ["map_field_exact", _, object[] key, var value] && key is ["atom", _, string field])
                    BindPattern(value, MapValue(shape, field), env);
        }
        if (term is ["tuple", _, var fields])
        {
            int index = 0;
            foreach (var field in Items(fields))
            {
                BindPattern(field, shape.Kind == "tuple" && index < shape.Parts.Length ? shape.Parts[index] : Unknown, env);
                index++;
            }
        }
    }

    private Shape Infer(object[] expr, Dictionary<string, Shape> env)
    {
        if (--remainingTypes < 0) return Unknown;
        switch (expr)
        {
            case ["atom" or "integer", _, _]:
                return TypeOf(expr, env);
            case ["float", _, _]: return new("float");
            case ["op", _, "-", object[] negative] when negative is ["integer", _, var magnitude]:
                return new("integer", "-" + magnitude);
            case ["op", _, string op, object[] a, object[] b]:
                var lhs = Infer(a, env);
                if (op is "andalso" or "orelse")
                {
                    var branch = new Dictionary<string, Shape>(env);
                    if (op == "orelse" && !Reject(a, branch)) return new("atom", "true");
                    if (op == "andalso" && !Refine(a, branch)) return new("atom", "false");
                    if (lhs.Kind == "atom" && lhs.Value == (op == "orelse" ? "true" : "false")) return lhs;

                    return Join([new Shape("atom", op == "orelse" ? "true" : "false"), Infer(b, branch)]);
                }
                var rhs = Infer(b, env);
                if (lhs.Kind == "none" || rhs.Kind == "none") return Bottom;
                if (op is "==" or "=:=" or "/=" or "=/=" or "<" or "=<" or ">" or ">=") return new("boolean");
                if (op is "+" or "-" or "*" or "/" or "div" or "rem")
                {
                    var required = new Shape(op is "div" or "rem" ? "integer" : "number");
                    if (Disjoint(lhs, required) || Disjoint(rhs, required))
                    {
                        Warn(expr[1], "bad-arithmetic", $"Operator {op} cannot accept {lhs} and {rhs}.");

                        return Bottom;
                    }
                    if (op is "/" or "div" or "rem" && rhs is { Kind: "integer", Value: "0" })
                    {
                        Warn(expr[1], "bad-arithmetic", $"Operator {op} has a zero divisor.");

                        return Bottom;
                    }
                    BindPattern(a, required, env);
                    BindPattern(b, required, env);
                    if (op is "div" or "rem" && b[0] is "var") Exclude(b, ["integer", expr[1], 0], env);
                    if (IntegerMath(op, lhs, rhs) is { } math) return math;
                }
                if (op is "div" or "rem" or "band" or "bor" or "bxor" or "bsl" or "bsr") return new("integer");
                if (op == "/") return new("float");
                if (op is "+" or "-" or "*")
                    return Arithmetic(lhs, rhs);

                return Unknown;
            case ["cons", _, object[] head, object[] tail]:
                var elementsInList = new List<Shape> { Infer(head, env) };
                while (tail is ["cons", _, object[] next, object[] rest])
                {
                    elementsInList.Add(Infer(next, env));
                    tail = rest;
                }
                var end = Infer(tail, env);
                if (end.Kind != "list") return Unknown;
                if (end.Value != "[]") elementsInList.Add(end.Parts.FirstOrDefault() ?? Unknown);

                return Bound(new("list", "+", Join(elementsInList)));
            case ["bin", _, var elements]:
                return BinaryShape(elements, env, false);
            case ["case", _, object[] input, var cases]:
                return BranchType(
                    cases,
                    env,
                    Infer(input, env),
                    input
                );
            case ["try", _, var expressions, var success, var failures, var after]:
                var normal = new Dictionary<string, Shape>(env);
                var valueOfTry = Sequence(expressions, normal);
                if (Items(success).Any()) valueOfTry = BranchType(success, normal, valueOfTry);
                var caught = BranchType(failures, new(env));
                if (Sequence(after, new(env)).Kind == "none") return Bottom;

                return Join([valueOfTry, caught]);
            case ["receive", _, var messages, object[] timeout, var onTimeout]:
                Infer(timeout, env);

                return Join([BranchType(messages, new(env)), Sequence(onTimeout, new(env))]);
            case ["block", _, var body]:
                return Sequence(body, env);
            case ["if" or "receive", _, var alternatives]:
                return BranchType(alternatives, env);
            case ["nil", _]: return new("list", "[]");
            case ["string", _, _] or ["lc", _, _, _]: return new("list");
            case ["map", _, var entries]:
                return MapShape(entries, x => Infer(x, env), new("map", "closed"));
            case ["map", _, object[] origin, var changes]:
                var initial = Infer(origin, env);
                if (Disjoint(initial, new("map")))
                {
                    Warn(expr[1], "impossible-match", $"Cannot update non-map {initial}.");

                    return Bottom;
                }
                BindPattern(origin, new("map"), env);

                return MapShape(
                    changes,
                    x => Infer(x, env),
                    initial,
                    update: true
                );
            case ["record", _, string tag, var init]:
                return RecordShape(
                    tag,
                    Items(init),
                    x => Infer(x, env),
                    constructing: true
                );
            case ["record", _, object[] previous, string recordName, var updates]:
                var basis = RecordAccess(
                    recordName,
                    previous,
                    env,
                    expr[1]
                );

                return basis.Kind == "none" ? Bottom : RecordShape(
                    recordName,
                    Items(updates),
                    x => Infer(x, env),
                    basis
                );
            case ["record_field", _, object[] targetRecord, string recordTag, object[] fieldNode] when fieldNode is ["atom", _, string fieldName]:
                var record = RecordAccess(
                    recordTag,
                    targetRecord,
                    env,
                    expr[1]
                );
                int slot = FieldIndex(recordTag, fieldName);

                return record.Kind == "none" ? Bottom : slot > 0 && slot < record.Parts.Length ? record.Parts[slot] : Unknown;
            case ["fun", _, object[] descriptor]:
                if (descriptor is ["clauses", var clauses]) return Lambda(clauses, env);
                if (descriptor is ["function", string localName, var arity])
                    return Reference(new(Module, localName, Number(arity)));
                if (descriptor is ["function", object[] m, object[] f, object[] n] &&
                    m is ["atom", _, string mod] && f is ["atom", _, string member] && n is ["integer", _, var count])
                    return Reference(new(mod, member, Number(count)));

                return new("fun");
            case ["named_fun", _, string self, var namedClauses]:
                return Lambda(namedClauses, env, self);
            case ["var", var loc, string name]:
                var value = env.GetValueOrDefault(name, Unknown);
                if (checking) variableTypes[SourceOffset(loc)] = value;

                return value;
            case ["tuple", _, var fields]:
                var values = Items(fields).OfType<object[]>().Select(x => Infer(x, env)).ToArray();

                return values.Any(x => x.Kind == "none") ? Bottom : Bound(new("tuple", "", values));
            case ["match", _, var pattern, object[] right]:
                var shape = Infer(right, env);
                if (shape.Kind == "none") return Bottom;
                if (Disjoint(Pattern(pattern, env), shape))
                {
                    Warn(expr[1], "impossible-match", $"Pattern cannot match {shape}.");

                    return Bottom;
                }
                shape = Narrow(Pattern(pattern, env), shape);
                BindPattern(pattern, shape, env);

                return shape;
            case ["call", var pos, object[] target, var args]:
                string module = Module;
                if (target is ["remote", _, object[] owner, object[] remote] && owner is ["atom", _, string nameOfModule])
                {
                    module = nameOfModule;
                    target = remote;
                }
                var operands = Items(args).OfType<object[]>().ToArray();
                if (target is not ["atom", _, string called])
                    return Invoke(Infer(target, env), operands.Select(x => Infer(x, env)).ToArray(), pos);
                if (called == "apply" && operands.Length is 2 or 3 &&
                    (module == "erlang" || module == Module && !definitions.Contains(new(Module, called, operands.Length))))
                    return Apply(operands, env, pos);
                if (expr[2] is object[] { Length: 3 })
                    module = Imports.GetValueOrDefault((called, operands.Length), Module);
                if (module == "lists" && FoldLiteral(
                    called,
                    operands,
                    env,
                    pos
                ) is { } folded) return folded;
                var actual = operands.Select(x => Infer(x, env)).ToArray();

                bool bif = module == "erlang" || module == Module && !definitions.Contains(new(Module, called, actual.Length));
                if ((module == "maps" && called == "get" || bif && called == "map_get") &&
                    actual is [{ Kind: "atom", Value: { } keyName }, var map, ..])
                {
                    var answer = Lookup(
                        map,
                        keyName,
                        pos,
                        actual.ElementAtOrDefault(2)
                    );
                    if (actual.Length == 2)
                        BindPattern(operands[1], new("map", "", new Shape("field", keyName, answer)), env);

                    return answer;
                }
                if (bif && called is "byte_size" or "bit_size" && actual is [var binary])
                {
                    if (Disjoint(binary, Bits(0, 1)))
                    {
                        Warn(pos, "bad-segment", $"{called}/1 requires a bitstring.");

                        return Bottom;
                    }
                    BindPattern(operands[0], Bits(0, 1), env);
                    if (binary.Kind == "binary" && Size(binary) is (var size, 0))
                        return new("integer", (called == "bit_size" ? size : size / 8 + (size % 8 == 0 ? 0 : 1)).ToString());

                    return new("integer", "0..");
                }
                if (module == "lists" && called == "reverse" && actual is [var list] && list.Kind == "list") return list;

                var key = new Function(module, called, actual.Length);
                var answerType = Call(key, actual, pos);
                if (answerType.Kind != "none" && flow != null && flow.Results.TryGetValue(key, out var candidates))
                {
                    var success = candidates.Where(c => c.Result.Kind != "none" &&
                        !c.Arguments.Zip(actual).Any(pair => Disjoint(pair.First, pair.Second))).ToArray();
                    if (success.Length > 0)
                        for (int i = 0; i < operands.Length; i++)
                            if (operands[i][0] is "var" && success.All(c => !ContainsParameter(c.Arguments[i])))
                                BindPattern(operands[i], Join(success.Select(c => c.Arguments[i])), env);
                }

                return answerType;
        }

        return Unknown;
    }

    internal string DescribeTypes(Function key)
    {
        if (!signatures.TryGetValue(key, out var choices) && !inferredTypes.TryGetValue(key, out choices)) return "";

        return string.Concat(choices.Select(s => $"\n{key.Name}({string.Join(", ", s.Arguments.AsEnumerable())}) -> {s.Result}"));
    }
}
