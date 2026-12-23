using System.Numerics;

namespace Erlang.Analysis;

public partial class AnalysisModule
{
    // Open endpoints represent infinities. A singleton retains the legacy literal encoding.
    private readonly record struct Interval(BigInteger? Low, BigInteger? High)
    {
        internal Interval Intersect(Interval other) => new(
            Low == null || Low < other.Low ? other.Low : Low,
            High == null || High > other.High ? other.High : High);

        internal Shape ToShape() => Low > High ? Bottom :
            new("integer", Low == High ? Low?.ToString() : $"{Low}..{High}");
    }

    private static Interval Limits(Shape shape)
    {
        var ends = shape.Value?.Split("..");
        if (ends == null) return default;

        return new(BigInteger.TryParse(ends[0], out var low) ? low : null,
            BigInteger.TryParse(ends[^1], out var high) ? high : null);
    }

    private static Shape? IntegerMath(string op, Shape left, Shape right)
    {
        if (left.Kind != "integer" || right.Kind != "integer") return null;
        var a = Limits(left);
        var b = Limits(right);
        if (op == "+") return new Interval(a.Low + b.Low, a.High + b.High).ToShape();
        if (op == "-") return new Interval(a.Low - b.High, a.High - b.Low).ToShape();
        if (a.Low is not { } x || a.High is not { } y || b.Low is not { } u || b.High is not { } v) return null;
        if (op == "*" && x.GetBitLength() + y.GetBitLength() + u.GetBitLength() + v.GetBitLength() < 16384)
        {
            BigInteger[] values = [x * u, x * v, y * u, y * v];

            return new Interval(values.Min(), values.Max()).ToShape();
        }
        if (x == y && u == v && u != 0 && op is "div" or "rem")
            return new("integer", (op == "div" ? x / u : x % u).ToString());

        return null;
    }

    // Only conditions required on every successful path belong to a public signature.
    private Relation[] Relations(object[] patterns, object guards)
    {
        if (Items(guards).ToArray() is not [var sequence]) return [];
        var relations = new List<Relation>();

        int Index(string name) => name == "_" ? -1 :
            Array.FindIndex(patterns, p => p is object[] v && v is ["var", _, string arg] && arg == name);

        void VisitTest(object[] test)
        {
            if (test is ["op", _, "andalso", object[] first, object[] second])
            {
                VisitTest(first);
                VisitTest(second);
            }
            if (test is ["op", _, string op, object[] a, object[] b] && ReverseTest(op) != null &&
                a is ["var", _, string x] && b is ["var", _, string y] && Index(x) >= 0 && Index(y) >= 0)
                relations.Add(new(Index(x), op, Index(y)));
        }
        foreach (var test in Items(sequence).OfType<object[]>()) VisitTest(test);

        return relations.ToArray();
    }

    private static bool Allows(Relation condition, Shape[] args)
    {
        var a = args[condition.Left];
        var b = args[condition.Right];
        if (condition.Operator == "=:=") return !Disjoint(a, b);
        if (condition.Operator == "=/=") return !(a.Kind is "integer" or "atom" && a.Value != null &&
            !a.Value.Contains("..") && Same(a, b));
        if (a.Kind != "integer" || b.Kind != "integer") return true;
        var x = Limits(a);
        var y = Limits(b);

        return condition.Operator switch
        {
            "<" => !(x.Low >= y.High),
            "=<" => !(x.Low > y.High),
            ">" => !(y.Low >= x.High),
            ">=" => !(y.Low > x.High),
            _ => true
        };
    }

    private bool Compare(
        object[] a,
        object[] b,
        string op,
        Dictionary<string, Shape> env
    )
    {
        if (op is ">" or ">=") return Compare(
            b,
            a,
            op == ">" ? "<" : "=<",
            env
        );
        var left = Pattern(a, env);
        var right = Pattern(b, env);
        // Erlang also orders non-numeric terms. Never infer integer() from ordering alone.
        if (left.Kind != "integer" || right.Kind != "integer") return true;
        int delta = op == "<" ? 1 : 0;
        if (a is ["var", _, string first] && b is ["var", _, string second] && first == second) return delta == 0;
        var l = Limits(left);
        var r = Limits(right);
        if (l.Low + delta > r.High) return false;
        if (a is ["var", _, string x]) env[x] = l.Intersect(new(null, r.High - delta)).ToShape();
        if (b is ["var", _, string y]) env[y] = r.Intersect(new(l.Low + delta, null)).ToShape();

        return true;
    }

    private static string? ReverseTest(string op) => op switch
    {
        "<" => ">=",
        ">" => "=<",
        "=<" => ">",
        ">=" => "<",
        "=:=" => "=/=",
        "=/=" => "=:=",
        _ => null
    };

    private bool Reject(object[] test, Dictionary<string, Shape> env)
    {
        if (test is ["op", _, string op, object[] left, object[] right] && ReverseTest(op) is { } opposite)
            return Refine(["op", test[1], opposite, left, right], env);
        if (test is ["op", _, "not", object[] inner]) return Refine(inner, env);
        if (test is ["op", _, "orelse", object[] a, object[] b]) return Reject(a, env) && Reject(b, env);
        if (test is ["call", _, object[] fn, var args] && fn is ["atom", _, string guard] &&
            guard is "is_integer" or "is_atom" or "is_binary" or "is_map" or "is_tuple" or "is_list" &&
            Items(args).ToArray() is [object[] variable] && variable is ["var", _, string name])
        {
            var input = Pattern(variable, env);
            if (input.Kind == guard[3..]) return false;
            if (input.Kind == "union")
            {
                env[name] = Join(input.Parts.Where(p => p.Kind != guard[3..]));

                return env[name].Kind != "none";
            }
        }

        return test is not ["atom", _, "true"];
    }

    private bool Exclude(object[] a, object[] b, Dictionary<string, Shape> env)
    {
        if (a is not ["var", _, _] && b is ["var", _, _]) return Exclude(b, a, env);
        var current = Pattern(a, env);
        var excluded = Pattern(b, env);
        if (excluded.Value == null || excluded.Kind is not ("integer" or "atom") ||
            excluded.Kind == "integer" && excluded.Value.Contains("..")) return true;
        if (Same(current, excluded)) return false;
        if (a is not ["var", _, string n]) return true;
        if (current.Kind == "union") env[n] = Join(current.Parts.Where(x => !Same(x, excluded)));
        if (current.Kind == "integer" && excluded.Kind == "integer" && Limits(excluded).Low is { } value)
        {
            var range = Limits(current);
            env[n] = Join([range.Intersect(new(null, value - 1)).ToShape(), range.Intersect(new(value + 1, null)).ToShape()]);
        }

        return env.GetValueOrDefault(n, Unknown).Kind != "none";
    }
}
