using N = DirectOtpNames;
using B = DirectOtpSegmentNames;
using P = Erlang.Compiler.Passes.PassPrimitives;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Erlang truncates an integer to its low byte before matching both
    // nibbles. Require the two fresh variables and the default integer
    // segment. A non-integer fails during construction before the match.
    private void BindNibbles(object[] target, object[] source)
    {
        if (source is not [B.Binary, var site, var segments]
            || P.Each(segments).ToArray() is not [object[] part]
            || part is not [B.Element, _, object[] input, B.Default, B.Default]
            || input is not [N.Variable, _, _]
            || target is not [B.Binary, _, var fields]
            || P.Each(fields).ToArray() is not [object[] first, object[] second])
            throw Unsupported(source);

        string Variable(object[] segment)
        {
            if (segment is not [B.Element, _, object[] value, object[] width, B.Default]
                || value is not [N.Variable, _, string key] || key == N.Ignored || variables.ContainsKey(key)
                || width is not [N.Integer, _, B.Nibble])
                throw Unsupported(segment);

            return key;
        }

        string high = Variable(first);
        string low = Variable(second);
        if (high == low)
            throw Unsupported(target);
        string pair = Fresh();
        var call = new DirectOtpValue(
            "DirectOtpBinary.Nibbles",
            new DirectOtpValue("context"),
            FrameValue(SourceLine(site)),
            Value(input)
        );
        code.Line("var " + pair + " = " + code.Render(call) + ";");
        variables.Add(high, new(pair + ".High"));
        variables.Add(low, new(pair + ".Low"));
    }
}
