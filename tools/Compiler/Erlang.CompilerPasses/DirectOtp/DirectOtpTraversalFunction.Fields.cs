using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using P = Erlang.Compiler.Passes.PassPrimitives;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Evaluate each supplied expression once before testing the original
    // map. Then apply updates in source order, retaining exact-field checks.
    private DirectOtpValue UpdateFields(object[] expression)
    {
        if (expression is not [N.Map, var at, object[] source, var entries] || source is not [N.Variable, _, _])
            throw Unsupported(expression);
        var fields = P.Each(entries).ToArray();
        if (fields.Length == 0)
            throw Unsupported(expression);
        var pending = new List<(DirectOtpValue Key, DirectOtpValue Value, bool Exact)>();
        var map = Value(source);
        foreach (object field in fields)
        {
            if (field is not object[] parts || parts is not [N.Field or T.ExactField, _, object[] key, var value]
                || key is not ([N.Literal, _, _] or [N.Variable, _, _] or [N.Integer, _, _]))
                throw Unsupported(field);
            pending.Add((Value(key), Store(Value(value)), parts[0] is T.ExactField));
        }
        foreach (var item in pending)
        {
            map = Store(new DirectOtpValue(
                "DirectOtpLibrary.Put",
                new DirectOtpValue("context"),
                FrameValue(SourceLine(at)),
                map,
                item.Key,
                item.Value,
                new DirectOtpValue(item.Exact ? "true" : "false")
            ));
        }

        return map;
    }
}
