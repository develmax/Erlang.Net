namespace Erlang.Analysis;

public partial class AnalysisModule
{
    private static readonly Shape Bottom = new("none");
    private const int UnionLimit = 12;
    private const int ShapeDepth = 10;
    private const int ShapeBudget = 256;
    private const int EvaluationBudget = 100000;
    private bool checking;
    private FlowGraph? flow;

    private void Warn(object position, string code, string message)
    {
        if (checking) Report(
            SourceOffset(position),
            code,
            message,
            2
        );
    }

    private static Shape Join(IEnumerable<Shape> candidates)
    {
        var parts = new List<Shape>();
        foreach (var item in candidates)
        {
            if (item.Kind == "none") continue;
            if (item.Kind == "term") return Unknown;
            foreach (var option in item.Kind == "union" ? item.Parts : [item])
            {
                if (parts.Any(p => Same(p, option))) continue;
                if (parts.Count == UnionLimit) return Unknown;
                parts.Add(option);
            }
        }

        return parts.Count switch
        {
            0 => Bottom,
            1 => parts[0],
            _ => new("union", null, parts.ToArray())
        };
    }

    private static bool Same(Shape a, Shape b) =>
        ReferenceEquals(a, b) || a.Kind == b.Kind && a.Value == b.Value &&
        a.Parts.Length == b.Parts.Length && a.Parts.Zip(b.Parts).All(p => Same(p.First, p.Second));

    private static Shape Bound(Shape shape)
    {
        int remaining = ShapeBudget;

        Shape Limit(Shape value, int depth)
        {
            if (depth > ShapeDepth || --remaining < 0) return Unknown;
            if (value.Parts.Length == 0) return value;
            var parts = value.Parts.Select(p => Limit(p, depth + 1)).ToArray();

            return value.Kind == "union" ? Join(parts) : new(value.Kind, value.Value, parts);
        }

        var result = Limit(shape, 0);

        return remaining < 0 ? Unknown : result;
    }

    private static Shape MapValue(Shape map, string key) =>
        map.Kind == "map" ? map.Parts.FirstOrDefault(x => x.Value == key)?.Parts.FirstOrDefault() ?? Unknown : Unknown;

    private static Shape Narrow(Shape a, Shape b)
    {
        if (a.Kind == "none" || b.Kind == "none" || Disjoint(a, b)) return Bottom;
        if (a.Kind == "term") return b;
        if (b.Kind == "term") return a;
        if (a.Kind == "param" && b.Kind != "param") return b;
        if (b.Kind == "param" && a.Kind != "param") return a;
        if (a.Kind == "union") return Join(a.Parts.Select(x => Narrow(x, b)));
        if (b.Kind == "union") return Join(b.Parts.Select(x => Narrow(a, x)));
        if (a.Kind == "tuple" && b.Kind == "tuple" && a.Value != null && b.Value != null)
            return new("tuple", "", a.Parts.Zip(b.Parts, Narrow).ToArray());
        if (a.Kind == "map" && b.Kind == "map") return MergeMaps(a, b);
        if (a.Kind == "integer" && b.Kind == "integer") return Limits(a).Intersect(Limits(b)).ToShape();
        if (a.Kind == "binary" && b.Kind == "binary")
        {
            var (x, u) = Size(a);
            var (y, v) = Size(b);

            return u == 0 || v != 0 && u % v == 0 && x >= y ? a : b;
        }
        if (a.Kind == "number" || a.Value == null && b.Value != null || b.Kind == "boolean" && a.Value == null) return b;

        return a;
    }

    private Shape Pattern(object node, Dictionary<string, Shape> env) => node switch
    {
        object[] t when t is ["var", _, string name] => env.GetValueOrDefault(name, Unknown),
        object[] t when t is ["atom", _, string atom] => new("atom", atom),
        object[] t when t is ["integer", _, var n] => new("integer", n.ToString()),
        object[] t when t is ["tuple", _, var items] => new("tuple", "", Items(items).Select(x => Pattern(x, env)).ToArray()),
        object[] t when t is ["map", _, var entries] => MapShape(entries, x => Pattern(x, env), new("map")),
        object[] t when t is ["bin", _, var elements] => BinaryShape(elements, env, true),
        object[] t when t is ["record", _, string tag, var fields] => RecordShape(tag, Items(fields), x => Pattern(x, env)),
        object[] t when t is ["op", _, "-", object[] n] && n is ["integer", _, var v] => new("integer", "-" + v),
        object[] t when t is ["nil", _] => new("list", "[]"),
        object[] t when t is ["string", _, _] => new("list"),
        _ => Unknown
    };

    private bool Refine(object[] test, Dictionary<string, Shape> env)
    {
        if (test is ["op", _, "not", object[] inner]) return Reject(inner, env);
        if (test is ["op", _, "orelse", object[] lhs, object[] rhs])
        {
            var other = new Dictionary<string, Shape>(env);
            bool yes = Refine(lhs, env);
            bool no = Reject(lhs, other) && Refine(rhs, other);
            if (no) foreach (var (key, value) in other) env[key] = yes ? Join([env.GetValueOrDefault(key, Unknown), value]) : value;

            return yes || no;
        }
        if (test is ["op", _, "<" or ">" or "=<" or ">=", object[] x, object[] y])
            return Compare(
                x,
                y,
                (string)test[2],
                env
            );
        if (test is ["op", _, "=/=", object[] p, object[] q]) return Exclude(p, q, env);
        if (test is ["op", _, "andalso", object[] left, object[] right])
            return Refine(left, env) && Refine(right, env);
        if (test is ["op", _, "=:=", object[] a, object[] b])
        {
            if (SizeTest(a, b, env) is { } sizeResult) return sizeResult;
            if (SizeTest(b, a, env) is { } reversed) return reversed;
            var overlap = Narrow(Pattern(a, env), Pattern(b, env));
            if (a is ["var", _, string first]) env[first] = overlap;
            if (b is ["var", _, string second]) env[second] = overlap;

            return overlap.Kind != "none";
        }
        if (test is ["atom", _, "false"]) return false;
        if (test is not ["call", _, object[] target, var args]) return true;
        if (target is ["remote", _, object[] owner, object[] remote] && owner is ["atom", _, "erlang"]) target = remote;
        if (target is ["atom", _, "is_map_key"] && Items(args).ToArray() is [object[] keyTerm, object[] map] &&
            keyTerm is ["atom", _, string label])
        {
            var required = Narrow(Pattern(map, env), new("map", "", new Shape("field", label, Unknown)));
            if (map is ["var", _, string mapName]) env[mapName] = required;

            return required.Kind != "none";
        }
        if (target is ["atom", _, "is_record"] && Items(args).ToArray() is [object[] subject, object[] record] &&
            record is ["atom", _, string tag])
        {
            var expected = Narrow(Pattern(subject, env), RecordShape(tag, [], _ => Unknown));
            if (subject is ["var", _, string recordName]) env[recordName] = expected;

            return expected.Kind != "none";
        }
        if (target is not ["atom", _, string guard] || Items(args).ToArray() is not [object[] arg]) return true;
        var kind = guard switch
        {
            "is_atom" or "is_integer" or "is_number" or "is_float" or "is_list" or "is_tuple" or
            "is_binary" or "is_boolean" or "is_map" or "is_pid" or "is_reference" or "is_port" => guard[3..],
            "is_function" => "fun",
            _ => "term"
        };
        var type = Narrow(Pattern(arg, env), guard == "is_bitstring" ? Bits(0, 1) : new(kind));
        if (arg is ["var", _, string name]) env[name] = type;

        return type.Kind != "none";
    }

    private bool Guards(object guards, Dictionary<string, Shape> env)
    {
        var alternatives = Items(guards).ToArray();
        if (alternatives.Length == 0) return true;
        var possible = new List<Dictionary<string, Shape>>();
        foreach (var sequence in alternatives)
        {
            var trial = new Dictionary<string, Shape>(env);
            var tests = Items(sequence).OfType<object[]>().ToArray();
            // Revisit comparisons after later type guards have supplied their domains.
            if (tests.All(test => Refine(test, trial)) && tests.Where(test => test is ["op", _, "<" or ">" or "=<" or ">=", _, _])
                .All(test => Refine(test, trial))) possible.Add(trial);
        }
        if (possible.Count == 0) return false;
        foreach (var name in env.Keys.ToArray()) env[name] = Join(possible.Select(x => x[name]));

        return true;
    }

    private Shape Sequence(object body, Dictionary<string, Shape> env)
    {
        var result = Unknown;
        foreach (var expression in Items(body).OfType<object[]>())
        {
            if (result.Kind == "none")
            {
                Warn(expression[1], "unreachable-expression", "The preceding expression cannot return normally.");
                break;
            }
            result = Infer(expression, env);
        }

        return result;
    }

    private Shape BranchType(
        object alternatives,
        Dictionary<string, Shape> environment,
        Shape? input = null,
        object[]? source = null
    )
    {
        if (input?.Kind == "none") return Bottom;
        var options = new List<Shape>();
        var exits = new List<Dictionary<string, Shape>>();
        var remaining = new Dictionary<string, Shape>(environment);
        bool reachable = true;
        foreach (var clause in Items(alternatives).OfType<object[]>())
        {
            var local = new Dictionary<string, Shape>(remaining);
            if (!reachable)
            {
                Warn(clause[1], "unreachable-clause", "Earlier conditions cover all remaining values.");
                continue;
            }
            var pattern = Items(clause[2]).FirstOrDefault();
            if (input != null && pattern != null)
            {
                var residual = source is ["var", _, string sourceName] ? remaining.GetValueOrDefault(sourceName, input) : input;
                var matched = Narrow(residual, Pattern(pattern, local));
                if (matched.Kind == "none")
                {
                    Warn(clause[1], "unreachable-clause", $"Pattern cannot match {input}.");
                    continue;
                }
                BindPattern(pattern, matched, local);
                if (source is ["var", _, string variable]) local[variable] = matched;
            }
            if (source != null && pattern is object[] label && !Items(clause[3]).Any())
            {
                if (label is ["atom", _, "true" or "false"] && source[0] is "call" or "op")
                {
                    bool positive = label[2] is "true";
                    if (!(positive ? Refine(source, local) : Reject(source, local)))
                    {
                        Warn(clause[1], "unreachable-clause", "Condition cannot match this branch.");
                        continue;
                    }
                    reachable = positive ? Reject(source, remaining) : Refine(source, remaining);
                }
                else if (source[0] is "var" && label[0] is "atom" or "integer")
                    reachable = Exclude(source, label, remaining);
            }
            if (input == null && pattern == null && Items(clause[3]).ToArray() is [var guardList] &&
                Items(guardList).ToArray() is [object[] single]) reachable = Reject(single, remaining);
            if (!Guards(clause[3], local))
            {
                Warn(clause[1], "impossible-guard", "Guard cannot succeed for these bindings.");
                continue;
            }
            var result = Sequence(clause[4], local);
            options.Add(result);
            if (result.Kind != "none") exits.Add(local);
        }
        if (exits.Count > 0)
            foreach (var name in exits[0].Keys.Where(n => exits.All(x => x.ContainsKey(n))))
                environment[name] = Join(exits.Select(x => x[name]));

        return Join(options);
    }
}
