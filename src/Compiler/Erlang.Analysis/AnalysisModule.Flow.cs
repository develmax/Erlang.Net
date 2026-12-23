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
        if (a.Kind == "map" && b.Kind == "map" && b.Value != null) return b;
        if (a.Kind == "number" || a.Value == null && b.Value != null || b.Kind == "boolean" && a.Value == null) return b;

        return a;
    }

    private Shape Pattern(object node, Dictionary<string, Shape> env) => node switch
    {
        object[] t when t is ["var", _, string name] => env.GetValueOrDefault(name, Unknown),
        object[] t when t is ["atom", _, string atom] => new("atom", atom),
        object[] t when t is ["integer", _, var n] => new("integer", n.ToString()),
        object[] t when t is ["tuple", _, var items] => new("tuple", "", Items(items).Select(x => Pattern(x, env)).ToArray()),
        object[] t when t is ["map", _, ..] => new("map"),
        object[] t when t is ["nil", _] => new("list", "[]"),
        object[] t when t is ["string", _, _] => new("list"),
        _ => Unknown
    };

    private bool Refine(object[] test, Dictionary<string, Shape> env)
    {
        if (test is ["op", _, "andalso", object[] left, object[] right])
            return Refine(left, env) && Refine(right, env);
        if (test is ["op", _, "=:=", object[] a, object[] b])
        {
            var overlap = Narrow(Pattern(a, env), Pattern(b, env));
            if (a is ["var", _, string first]) env[first] = overlap;
            if (b is ["var", _, string second]) env[second] = overlap;

            return overlap.Kind != "none";
        }
        if (test is ["atom", _, "false"]) return false;
        if (test is not ["call", _, object[] target, var args]) return true;
        if (target is ["remote", _, object[] owner, object[] remote] && owner is ["atom", _, "erlang"]) target = remote;
        if (target is not ["atom", _, string guard] || Items(args).ToArray() is not [object[] arg]) return true;
        var kind = guard switch
        {
            "is_atom" or "is_integer" or "is_number" or "is_float" or "is_list" or "is_tuple" or
            "is_binary" or "is_boolean" or "is_map" or "is_pid" or "is_reference" or "is_port" => guard[3..],
            "is_function" => "fun",
            _ => "term"
        };
        var type = Narrow(Pattern(arg, env), new(kind));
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
            if (Items(sequence).OfType<object[]>().All(test => Refine(test, trial))) possible.Add(trial);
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
        foreach (var clause in Items(alternatives).OfType<object[]>())
        {
            var local = new Dictionary<string, Shape>(environment);
            var pattern = Items(clause[2]).FirstOrDefault();
            if (input != null && pattern != null)
            {
                var matched = Narrow(input, Pattern(pattern, local));
                if (matched.Kind == "none")
                {
                    Warn(clause[1], "unreachable-clause", $"Pattern cannot match {input}.");
                    continue;
                }
                BindPattern(pattern, matched, local);
                if (source is ["var", _, string variable]) local[variable] = matched;
            }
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
