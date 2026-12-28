using System.Globalization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using static DirectOtpClause;

internal sealed class DirectOtpPattern(
    DirectOtpEmitter emitter,
    Dictionary<string, DirectOtpValue> bindings,
    List<string> conditions,
    Func<string> fresh,
    bool tuples,
    bool traversal,
    bool library = false
)
{
    private static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

    internal void Pattern(object node, string value)
    {
        if (node is not object[] fields)
            throw Unsupported(node);
        switch (fields)
        {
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
