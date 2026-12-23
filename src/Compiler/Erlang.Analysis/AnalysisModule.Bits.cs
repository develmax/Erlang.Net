namespace Erlang.Analysis;

public partial class AnalysisModule
{
    // A segment length denotes base + k * unit bits, k >= 0.
    private static Shape Bits(long length, long unit = 0) =>
        new("binary", length == 0 && unit == 8 ? null : $"{length}:{unit}");

    private static (long Base, long Unit) Size(Shape value)
    {
        if (value.Value?.Split(':') is [var x, var y] && long.TryParse(x, out var n) &&
            long.TryParse(y, out var u) && n >= 0 && u >= 0) return (n, u);

        return (0, 8);
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);

        return a;
    }

    private static bool DifferentSizes(Shape a, Shape b)
    {
        var (x, u) = Size(a);
        var (y, v) = Size(b);
        var gcd = Gcd(u, v);

        return u == 0 && x < y || v == 0 && y < x || (gcd == 0 ? x != y : (x - y) % gcd != 0);
    }

    private bool? SizeTest(object[] call, object[] expected, Dictionary<string, Shape> env)
    {
        if (call is not ["call", _, object[] fn, var args] || fn is not ["atom", _, "bit_size" or "byte_size"] ||
            Items(args).ToArray() is not [object[] variable] || variable is not ["var", _, string name] ||
            Pattern(expected, env) is not { Kind: "integer", Value: { } value } || !int.TryParse(value, out var n)) return null;
        if (n < 0) return false;
        var input = Pattern(variable, env);
        // byte_size rounds up even on non-aligned bitstrings.
        Shape length = fn[2] is "bit_size" || n == 0 ? Bits(n) :
            Join(Enumerable.Range(0, 8).Select(offset => Bits(8L * n - offset)));
        env[name] = Narrow(input, length);

        return env[name].Kind != "none";
    }

    private Shape BinaryShape(
        object elements,
        Dictionary<string, Shape> env,
        bool pattern,
        bool bind = false
    )
    {
        long length = 0, step = 0;
        foreach (var element in Items(elements).OfType<object[]>())
        {
            if (element is not ["bin_element", var pos, object[] value, var size, var flags]) return Bits(0, 1);
            object[] tags = flags is string ? [] : Items(flags).ToArray();
            bool bytes = tags.Any(x => x is "binary" or "bytes");
            bool bits = bytes || tags.Any(x => x is "bitstring" or "bits");
            bool floating = tags.Contains("float");
            if (tags.Any(x => x is "utf8" or "utf16" or "utf32")) return Bits(0, 8);
            long unit = bytes ? 8 : 1;
            foreach (var tag in tags.OfType<object[]>())
                if (tag is ["unit", var n] && long.TryParse(n.ToString(), out var u) && u is > 0 and <= 256) unit = u;
            var source = pattern ? Unknown : Infer(value, env);
            long width = 0, variable = 0;
            if (size is "default" && bits)
            {
                if (source.Kind == "binary") (width, variable) = Size(source);
                else variable = unit;
            }
            else if (size is "default") width = floating ? 64 : 8;
            else if (size is object[] expression && Pattern(expression, env) is { Kind: "integer", Value: { } arg } &&
                int.TryParse(arg, out var count) && count >= 0) width = count * unit;
            else variable = unit;
            if (value is ["string", _, var chars])
            {
                long countChars = chars is string str ? str.Length : Items(chars).LongCount();
                if (width > long.MaxValue / Math.Max(1, countChars)) return Bits(0, 1);
                width *= countChars;
            }
            else if (bind)
            {
                Shape type = bits ? Bits(width, variable) : floating ? new("float") : new("integer");
                if (!bits && !floating && variable == 0 && width is > 0 and <= 256)
                {
                    bool signed = tags.Contains("signed");
                    var limit = System.Numerics.BigInteger.One << (int)(signed ? width - 1 : width);
                    type = new Interval(signed ? -limit : 0, limit - 1).ToShape();
                }
                BindPattern(value, type, env);
            }
            else if (!pattern && Disjoint(source, bits ? Bits(0, size is "default" ? unit : 1) : new(floating ? "number" : "integer")))
            {
                Warn(pos, "bad-segment", $"Incompatible binary segment value {source}.");

                return Bottom;
            }
            if (width > long.MaxValue - length) return Bits(0, 1);
            length += width;
            step = Gcd(step, variable);
        }

        return Bits(length, step);
    }
}
