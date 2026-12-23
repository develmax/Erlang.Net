using System.Text.Json;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler;

/// <summary>Collect executable locations and lexical bindings from expanded Erlang forms.</summary>
public sealed class ErlangDebugMap
{
    private sealed record Site(
        string Module,
        string Function,
        string Path,
        int Line,
        int Column,
        int Id,
        string[] Names,
        Dictionary<string, string[]>? Records
    );

    private readonly Dictionary<(string, int), Site> points = [];

    public string Manifest => JsonSerializer.Serialize(points.Values);

    internal object Instrument(object forms, string path, IReadOnlyDictionary<string, string> includes)
    {
        string module = Path.GetFileNameWithoutExtension(path);
        string file = path;
        int id = 0;
        var records = new Dictionary<string, string[]>();
        foreach (var form in Each(forms).OfType<object[]>())
        {
            if (form is not ["attribute", _, "record", object[] definition] ||
                definition is not [string tag, var fields]) continue;
            var namesOfFields = new List<string>();
            foreach (var item in Each(fields).OfType<object[]>())
            {
                var field = item is ["typed_record_field", object[] raw, _] ? raw : item;
                if (field is ["record_field", _, object[] key, ..] && key is ["atom", _, string label])
                    namesOfFields.Add(label);
            }
            records[tag] = namesOfFields.ToArray();
        }
        int serial = 0;
        string function = "";
        var names = new HashSet<string>();
        Bind(forms, names);
        string frame = Fresh();
        var defined = Each(forms).OfType<object[]>().Where(f => f[0] is "function")
            .Select(f => ((string)f[2], Convert.ToInt32(f[3]))).ToHashSet();

        foreach (var form in Each(forms).OfType<object[]>())
        {
            if (form is ["attribute", _, "file", object[] info])
                file = includes.GetValueOrDefault(Chars(info[0]), path);
            if (form is ["function", _, string name, var arity, var clauses])
            {
                function = $"{name}/{arity}";
                Clauses(
                    clauses,
                    [],
                    true,
                    true
                );
            }
        }

        return forms;

        string Fresh()
        {
            string name;
            do
            {
                name = "_ErlangNetFrame" + ++serial;
            } while (!names.Add(name));

            return name;
        }

        object Variable(object pos) => new object[] { "var", pos, frame };

        object Probe(object pos, string operation, params object[] args) =>
            new object[] { "call", pos, new object[] { "remote", pos,
                new object[] { "atom", pos, "erl_net_debug" }, new object[] { "atom", pos, operation } }, From(args) };

        void Clauses(
            object clauses,
            SortedSet<string> parent,
            bool tail,
            bool enter = false,
            bool handler = false
        )
        {
            SortedSet<string>? common = null;
            foreach (var clause in Each(clauses).Cast<object[]>())
            {
                var visible = new SortedSet<string>(parent, StringComparer.Ordinal);
                Bind(clause[2], visible);
                var body = Sequence(
                    clause[4],
                    visible,
                    tail,
                    handler
                );
                if (common == null)
                    common = visible;
                else
                    common.IntersectWith(visible);
                if (enter)
                {
                    var pos = clause[1];
                    body.Insert(0, new object[] { "match", pos, Variable(pos), Probe(pos, "enter") });
                }
                clause[4] = From(body);
            }
            if (!enter && common != null)
                parent.UnionWith(common);
        }

        List<object> Sequence(
            object body,
            SortedSet<string> visible,
            bool tail,
            bool handler = false
        )
        {
            var result = new List<object>();
            var expressions = Each(body).Cast<object[]>().ToArray();
            foreach (var expr in expressions)
            {
                bool last = tail && ReferenceEquals(expr, expressions[^1]);
                object pos = expr[1];
                var (line, column) = Location(pos);
                int current = ++id;
                points[(module, current)] = new(
                    module,
                    function,
                    file,
                    line,
                    column,
                    current,
                    visible.ToArray(),
                    current == 1 && records.Count > 0 ? records : null
                );
                object values = new object[] { "tuple", pos, From(visible.Select(v => new object[] { "var", pos, v })) };
                result.Add(Probe(
                    pos,
                    handler && result.Count == 0 ? "caught" : "at",
                    Variable(pos),
                    new object[] { "atom", pos, module },
                    new object[] { "integer", pos, (long)current },
                    values
                ));
                bool branch = Branch(expr, visible, last);
                if (last && TailCall(expr))
                {
                    // Evaluate arguments while the caller is still visible. Leave the actual call in tail position.
                    var args = new List<object>();
                    foreach (var arg in Each(expr[3]))
                    {
                        object temp = new object[] { "var", pos, Fresh() };
                        result.Add(new object[] { "match", pos, temp, arg });
                        args.Add(temp);
                    }
                    expr[3] = From(args);
                    result.Add(Probe(pos, "tail", Variable(pos)));
                    result.Add(expr);
                }
                else
                    result.Add(last && !branch ? Probe(
                        pos,
                        "finish",
                        Variable(pos),
                        expr
                    ) : expr);
                for (var match = expr; match[0] is "match"; match = (object[])match[3])
                    Bind(match[2], visible);
            }

            return result;
        }

        bool TailCall(object[] expr)
        {
            if (expr is not ["call", _, object[] target, var arguments])
                return false;
            if (target is ["atom", _, string local])
                return defined.Contains((local, Each(arguments).Count()));

            return target is not ["remote", _, object[] { Length: 3 } remote, _] || remote[2] is not "erlang";
        }

        bool Branch(object[] expr, SortedSet<string> visible, bool tail)
        {
            switch (expr[0])
            {
                case "case":
                    Clauses(expr[3], visible, tail);

                    return true;
                case "if":
                    Clauses(expr[2], visible, tail);

                    return true;
                case "receive":
                    if (expr.Length == 5)
                    {
                        var handlers = new SortedSet<string>(visible, StringComparer.Ordinal);
                        var timeout = new SortedSet<string>(visible, StringComparer.Ordinal);
                        Clauses(expr[2], handlers, tail);
                        expr[4] = From(Sequence(expr[4], timeout, tail));
                        handlers.IntersectWith(timeout);
                        visible.UnionWith(handlers);
                    }
                    else
                        Clauses(expr[2], visible, tail);

                    return true;
                case "block":
                    expr[2] = From(Sequence(expr[2], visible, tail));

                    return true;
                case "fun" when expr[2] is object[] { Length: 2 } lambda && lambda[0] is "clauses":
                    string outer = frame;
                    string caller = function;
                    frame = Fresh();
                    function = caller + " fun";
                    var captures = new SortedSet<string>(StringComparer.Ordinal);
                    Bind(lambda[1], captures);
                    captures.IntersectWith(visible);
                    Clauses(
                        lambda[1],
                        captures,
                        true,
                        true
                    );
                    frame = outer;
                    function = caller;
                    break;
                case "match":
                    Branch((object[])expr[3], visible, false);
                    break;
                case "try":
                    expr[2] = From(Sequence(expr[2], new(visible, StringComparer.Ordinal), false));
                    Clauses(expr[3], new(visible, StringComparer.Ordinal), false);
                    Clauses(
                        expr[4],
                        new(visible, StringComparer.Ordinal),
                        false,
                        handler: true
                    );
                    expr[5] = From(Sequence(expr[5], new(visible, StringComparer.Ordinal), false));
                    break;
            }

            return false;
        }
    }

    private static (int, int) Location(object pos)
    {
        if (pos is Link)
            pos = Each(pos).OfType<object[]>().First(pair => pair[0] is "location")[1];

        return pos is object[] pair ? (Convert.ToInt32(pair[0]), Convert.ToInt32(pair[1])) : (Convert.ToInt32(pos), 1);
    }

    private static void Bind(object node, ISet<string> variables)
    {
        if (node is object[] { Length: 3 } variable && variable[0] is "var" && variable[2] is string name && name != "_")
            variables.Add(name);
        else if (node is object[] tuple)
        {
            foreach (var child in tuple)
                Bind(child, variables);
        }
        else if (node is Link)
        {
            foreach (var child in Each(node))
                Bind(child, variables);
        }
    }
}
