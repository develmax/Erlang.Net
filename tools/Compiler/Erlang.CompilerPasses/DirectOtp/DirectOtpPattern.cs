using System.Globalization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using B = DirectOtpSegmentNames;
using static DirectOtpClause;

internal sealed class DirectOtpPattern(
    DirectOtpEmitter emitter,
    Dictionary<string, DirectOtpValue> bindings,
    List<string> conditions,
    Func<string> fresh,
    bool tuples,
    bool traversal,
    bool library = false,
    DirectOtpCode? binary = null,
    bool compiler = false
)
{
    private static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

    private void Segments(
        object[] term,
        object segments,
        string current,
        DirectOtpCode code
    )
    {
        var fields = P.Each(segments).ToArray();
        if (fields.Length == 0)
        {
            conditions.Add(current + " is BitString { BitLength: 0 }");

            return;
        }
        if (compiler && fields is [object[] bytes]
            && bytes is [B.Element, _, object[] placeholder, B.Default, var flags]
            && placeholder is [N.Variable, _, N.Ignored] && flags is P.Link bytesType && P.Each(bytesType).ToArray() is [B.ByteTail])
        {
            conditions.Add(current + " is BitString { IsBinary: true }");

            return;
        }
        if (fields.Length is not (2 or 3)
            || fields[^1] is not object[] tail || tail is not [B.Element, _, object[] remainder, B.Default, var type]
            || remainder is not [N.Variable, _, _] || type is not P.Link tailType || P.Each(tailType).ToArray() is not [B.ByteTail])
            throw Unsupported(term);
        if (compiler && fields is [object[] leading, _]
            && leading is [B.Element, _, object[] item, object[] length, var format]
            && item is [N.Variable, _, _] && length is [N.Variable, _, string key]
            && bindings.TryGetValue(key, out var count)
            && format is P.Link markers && P.Each(markers).ToArray() is [B.Signed or B.Unsigned])
        {
            string first = fresh();
            string tailName = fresh();
            var read = new DirectOtpValue(
                "DirectOtpCompilerBinary.ReadInteger",
                new DirectOtpValue(current),
                count,
                new DirectOtpValue(P.Each(markers).First() is B.Signed ? "true" : "false"),
                new DirectOtpValue("out var " + first),
                new DirectOtpValue("out var " + tailName)
            );
            conditions.Add(code.Render(read, conditions.Count == 0 ? 0 : 1));
            Pattern(item, first);
            Pattern(remainder, tailName);

            return;
        }
        if (compiler && fields is [object[] literal, object[] next, _] && remainder is [N.Variable, _, N.Ignored]
            && literal is [B.Element, _, object[] chars, B.Default, var firstType] && firstType is P.Link
            && P.Each(firstType).ToArray() is [DirectOtpAssemblerNames.Utf8]
            && chars is [T.String, _, var bytesValue] && P.Each(bytesValue).ToArray() is [long prefix] && prefix is >= 0 and <= 127
            && next is [B.Element, _, object[] ignored, B.Default, var nextType] && nextType is P.Link
            && ignored is [N.Variable, _, N.Ignored] && P.Each(nextType).ToArray() is [DirectOtpAssemblerNames.Utf8])
        {
            conditions.Add("DirectOtpUtf8.AfterAscii(" + current + ", " + Number(prefix) + ")");

            return;
        }
        foreach (var segment in fields[..^1])
        {
            if (segment is not object[] row || row is not [B.Element, _, object[] target, object[] size, var tags]
                || target is not [N.Variable, _, _] || size is not [N.Integer, _, long width]
                || width is not (B.Word or B.DoubleWord) || tags is not P.Link fieldType)
                throw Unsupported(segment);
            var options = P.Each(fieldType).ToArray();
            if (compiler && options is [B.Big] && width == B.Word)
                options = [B.Big, B.Unsigned, N.Integer];
            if (options is not [B.Big or B.Little, B.Signed or B.Unsigned, N.Integer])
                throw Unsupported(segment);
            string little = options[0] is B.Little ? "true" : "false";
            string signed = options[1] is B.Signed ? "true" : "false";
            string integer = fresh();
            string rest = fresh();
            var test = new DirectOtpValue(
                "DirectOtpBinary.Prefix",
                new DirectOtpValue(current),
                new DirectOtpValue(Number(width)),
                new DirectOtpValue(little),
                new DirectOtpValue(signed),
                new DirectOtpValue("out var " + integer),
                new DirectOtpValue("out var " + rest)
            );
            conditions.Add(code.Render(test, conditions.Count == 0 ? 0 : 1));
            Pattern(target, integer);
            current = rest;
        }
        Pattern(remainder, current);
    }

    internal void Pattern(object node, string value)
    {
        if (node is not object[] fields)
            throw Unsupported(node);
        switch (fields)
        {
            case [B.Binary, _, var segments] when binary is not null:
                Segments(
                    fields,
                    segments,
                    value,
                    binary
                );

                return;
            case [N.Variable, _, N.Ignored]:
                return;
            case [N.Variable, _, string variable]:
                if (!bindings.TryAdd(variable, new(value)))
                    conditions.Add(value + ".Equals(" + bindings[variable].Code + ")");

                return;
            case [N.Literal, _, string atom]:
                conditions.Add(value + " is Atom { Name: " + emitter.Atom(atom) + " }");

                return;
            case [N.Integer or T.Character, _, long number] when traversal || fields[0] is N.Integer:
                string local = fresh();
                conditions.Add(value + " is Integer " + local + " && " + local + ".Value == " + Number(number));

                return;
            case [T.Operator, _, DirectOtpServiceNames.Subtract, object[] magnitude] when traversal && magnitude is [N.Integer, _, long positive]:
                Pattern(new object[] { N.Integer, fields[1], checked(-positive) }, value);

                return;
            case [N.Tuple, _, var items] when tuples:
                var patterns = P.Each(items).ToArray();
                string tuple = fresh();
                conditions.Add(value + " is TupleTerm { Items.Count: " + Number(patterns.Length) + " } " + tuple);
                for (int i = 0; i < patterns.Length; i++)
                    Pattern(patterns[i], tuple + ".Items[" + Number(i) + "]");

                return;
            case [N.EmptyList, _]:
                conditions.Add(value + " is Nil");

                return;
            case [N.List, _, var head, var tail]:
                string cell = fresh();
                conditions.Add(value + " is Cons " + cell);
                Pattern(head, cell + ".Head");
                Pattern(tail, cell + ".Tail");

                return;
            case [N.Match, _, var left, var right] when traversal:
                Pattern(left, value);
                Pattern(right, value);

                return;
            case [N.Map, _, var entries] when traversal:
                string map = fresh();
                conditions.Add(value + " is MapTerm " + map);
                foreach (object item in P.Each(entries))
                {
                    if (item is not object[] field || field is not [T.ExactField, _, object[] key, var pattern])
                        throw Unsupported(item);
                    string lookup = key switch
                    {
                        [N.Literal, _, string literal] => "Term.A(" + emitter.Atom(literal) + ")",
                        [N.Integer, _, long index] when compiler => "Term.I(" + Number(index) + ")",
                        [N.Variable, _, string variable] when bindings.TryGetValue(variable, out var bound) => bound.Code,
                        _ => throw Unsupported(item)
                    };
                    string found = fresh();
                    conditions.Add(map + ".TryGet(" + lookup + ", out var " + found + ") && " + found + " is not null");
                    Pattern(pattern, found);
                }

                return;
            case [T.String, _, var stringCodes] when library:
                foreach (object code in P.Each(stringCodes))
                {
                    string step = fresh();
                    conditions.Add(value + " is Cons " + step);
                    Pattern(new object[] { N.Integer, 0L, code }, step + ".Head");
                    value = step + ".Tail";
                }
                conditions.Add(value + " is Nil");

                return;
            case [T.Operator, _, T.Append, object[] prefix, var rest] when traversal && prefix is [T.String, _, var chars]:
                foreach (object code in P.Each(chars))
                {
                    string step = fresh();
                    conditions.Add(value + " is Cons " + step);
                    Pattern(new object[] { N.Integer, 0L, code }, step + ".Head");
                    value = step + ".Tail";
                }
                Pattern(rest, value);

                return;
            default:
                throw Unsupported(node);
        }
    }
}
