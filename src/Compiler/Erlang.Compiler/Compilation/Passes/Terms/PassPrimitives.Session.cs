using System.Numerics;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    // cerl_inline runs a linked child which owns private set tables. It sends one
    // reply to the parent. No state survives a module compilation.
    internal sealed class Session
    {
        public Session Pid => this;

        public readonly PassMailbox Inbox = new();
        public readonly List<(Session Child, Thread Worker)> Children = new();
        public PassSourceFiles? Files;
        public Asn1Services? Asn1;
        public bool TrapExit;
        public readonly Dictionary<object, object> Persistent = new(Exact.Instance);
        public readonly Dictionary<object, object> Dict = new(Exact.Instance);
        public readonly Dictionary<object, SessionTable> Tables = new();

        public string WorkingDirectory { get; set; } = Environment.CurrentDirectory;
        public string BuildVersion { get; set; } = BeamEmissionFormat.CompilerVersion;

        public Fault? Caught;
        public readonly PassRandom Random = new();
    }

    [ThreadStatic]
    internal static Session? Current;
    private static Session Local => Current ?? throw new InvalidOperationException(PassDiagnostics.MissingSession);
    public static string CompilerBuildVersion => Local.BuildVersion;

    public static object Receive(
        Func<object, Func<object>?> match,
        object timeout,
        Func<object>? after
    )
    {
        long? limit = timeout switch
        {
            "infinity" => null,
            long delay when delay >= 0 && delay <= uint.MaxValue => delay,
            _ => throw Failure("timeout_value")
        };
        var body = Local.Inbox.Select(match, limit) ?? after ?? throw Failure("timeout_value");

        return body();
    }

    private static object RunLinked(object body)
    {
        Session parent = Local;
        var child = new Session
        {
            Files = parent.Files,
            Asn1 = parent.Asn1,
            WorkingDirectory = parent.WorkingDirectory
        };
        try
        {
            Current = child;
            Apply(body, []);

            return child.Pid;
        }
        finally
        {
            Current = parent;
        }
    }

    // The tables belong to one compiler process. digraph uses protected
    // sets and a neighbour bag, cerl_inline uses private sets with keypos.
    internal sealed class SessionTable(int keyPosition, bool bag)
    {
        private readonly Dictionary<object, List<object>> rows = new(Exact.Instance);

        internal SessionTable Snapshot()
        {
            var copy = new SessionTable(keyPosition, bag);
            foreach (var pair in rows)
            {
                copy.rows.Add(pair.Key, [.. pair.Value]);
            }

            return copy;
        }

        private void Insert(object argument)
        {
            object[] objects = argument is object[]? [argument] : Each(argument).ToArray();
            object[] keys = objects.Select(row => Element(row, keyPosition)).ToArray();

            for (int i = 0; i < keys.Length; i++)
            {
                object key = keys[i];
                if (!bag || !rows.TryGetValue(key, out var entries))
                {
                    rows[key] = [objects[i]];
                }
                else if (!entries.Contains(objects[i], Exact.Instance))
                {
                    entries.Add(objects[i]);
                }
            }
        }

        public object Execute(string operation, object[] arguments)
        {
            if (operation == "tab2list")
            {
                return From(rows.Values.SelectMany(group => group));
            }

            if (operation == "info" && arguments[1] is "size")
            {
                return (long)rows.Values.Sum(group => group.Count);
            }

            object key = arguments[1];
            switch (operation)
            {
                case "insert":
                    Insert(key);

                    return "true";
                case "delete":
                    rows.Remove(key);

                    return "true";
                case "member":
                    return Bool(rows.ContainsKey(key));
                case "lookup":
                    return rows.TryGetValue(key, out var items) ? From(items) : Empty;
                case "lookup_element":
                    if (!rows.TryGetValue(key, out var records))
                    {
                        if (arguments.Length == 4)
                        {
                            return arguments[3];
                        }

                        throw Failure(ErlangErrorReasons.BadArgument);
                    }

                    int index = Int(arguments[2]);

                    return bag
                        ? From(records.Select(record => Element(record, index)))
                        : Element(records[0], index);
                case "update_counter":
                    if (bag || !rows.TryGetValue(key, out var previous))
                    {
                        throw Failure(ErlangErrorReasons.BadArgument);
                    }

                    var data = (object[])Tup(previous[0]).Clone();
                    object position = arguments[2];
                    int field = position is object[] pair ? Int(pair[0]) : keyPosition + 1;
                    if (field == keyPosition || field < 1 || field > data.Length)
                    {
                        throw Failure(ErlangErrorReasons.BadArgument);
                    }

                    object delta = position is object[] values ? values[1] : position;
                    if (data[field - 1] is not (long or BigInteger) || delta is not (long or BigInteger))
                    {
                        throw Failure(ErlangErrorReasons.BadArgument);
                    }

                    data[field - 1] = Binary("+", data[field - 1], delta);
                    previous[0] = data;

                    return data[field - 1];
                default:
                    throw new NotSupportedException(PassDiagnostics.MissingPrimitive("ets", operation, arguments.Length));
            }
        }
    }

    private static object TableOperation(string name, object[] arguments)
    {
        if (name != "new")
        {
            if (!Local.Tables.TryGetValue(arguments[0], out var table))
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }

            if (name == "delete" && arguments.Length == 1)
            {
                Local.Tables.Remove(arguments[0]);

                return "true";
            }

            return table.Execute(name, arguments);
        }

        int keyPosition = 1;
        bool bag = false;
        foreach (object option in Each(arguments[1]))
        {
            if (option is object[] { Length: 2 } pair && pair[0] is "keypos" && Int(pair[1]) > 0)
            {
                keyPosition = Int(pair[1]);
            }
            else if (option is "bag" or "set")
            {
                bag = option is "bag";
            }
            else if (option is not ("public" or "protected" or "private"))
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }
        }

        object id = new();
        Local.Tables[id] = new SessionTable(keyPosition, bag);

        return id;
    }
}
