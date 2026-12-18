using System.Collections.Concurrent;
using System.Text;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

/// <summary>Virtual devices and private processes for one asn1ct invocation.</summary>
internal sealed class Asn1Services : IDisposable
{
    internal sealed class ErlangCompilationRequested : Exception;

    // asn1ct_func is a private gen_server. Its callbacks never block or
    // call the parent. Dispatch in mailbox order, keeping state per server.
    private sealed class Server(string module, object state)
    {
        public object Dispatch(string operation, object request)
        {
            if (operation == "cast")
            {
                object[] cast = (object[])(Asn1Exports.Call(module, "handle_cast", [request, state]));
                state = cast[1];

                return "ok";
            }

            object[] reply = (object[])(Asn1Exports.Call(module, "handle_call", [request, Current!, state]));
            state = reply[^1];

            return reply[^2];
        }
    }

    private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MemoryStream> outputs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SessionTable> databases = new(StringComparer.Ordinal);
    private long sequence;

    private readonly Dictionary<string, byte[]>? files;
    private readonly Dictionary<string, DateTime>? times;

    internal Asn1Services(
        IReadOnlyDictionary<string, string> input,
        IReadOnlyDictionary<string, byte[]>? databaseFiles,
        IReadOnlyDictionary<string, DateTime>? modificationTimes
    )
    {
        files = databaseFiles?.ToDictionary(pair => Normalize(pair.Key), pair => pair.Value, StringComparer.Ordinal);
        times = modificationTimes?.ToDictionary(pair => Normalize(pair.Key), pair => pair.Value, StringComparer.Ordinal);
        foreach (var pair in input)
        {
            sources.Add(Normalize(pair.Key), pair.Value);
        }
    }

    private static string Normalize(string path) => Path.GetFullPath(path).Replace('\\', '/');

    private static string Characters(object value) => string.Concat(Each(value).Select(c => char.ConvertFromUtf32(Int(c))));

    internal IReadOnlyDictionary<string, byte[]> OutputFiles()
    {
        if (!outputs.Keys.Any(path => path.EndsWith(".erl", StringComparison.Ordinal)))
        {
            throw new InvalidDataException(PassDiagnostics.MissingAsnOutput);
        }

        var result = outputs.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);
        if (files is not null)
        {
            foreach (var entry in databases)
            {
                if (entry.Key.EndsWith(".asn1db", StringComparison.Ordinal))
                {
                    string name = Path.GetFileName(entry.Key);
                    result.Add(name, Asn1Database.Write(name, entry.Value));
                }
            }
        }

        return result;
    }

    private object Open(string name, object flags)
    {
        if (Each(flags).Contains("write"))
        {
            string file = Path.GetFileName(name);
            if (file.Length == 0 || Path.GetExtension(file) is not (".erl" or ".hrl"))
            {
                throw new InvalidDataException(PassDiagnostics.InvalidAsnOutput);
            }

            var output = new MemoryStream();
            outputs.Add(file, output);

            return new object[] { "ok", output };
        }

        return sources.TryGetValue(Normalize(name), out string? text)
            ? new object[] { "ok", new StringReader(text) }
            : new object[] { "error", "enoent" };
    }

    internal static object Call(string module, string method, object[] args)
    {
        var host = Current?.Asn1 ?? throw new InvalidOperationException(PassDiagnostics.MissingAsnSession);

        return host.Invoke(module, method, args);
    }

    // filelib:last_modified returns a calendar datetime. asn1_db:dbload/1
    // compares this with {{0,0,0},{0,0,0}} when the source is unavailable.
    private static object Timestamp(DateTime value) => new object[]
    {
        new object[] { (long)value.Year, (long)value.Month, (long)value.Day },
        new object[] { (long)value.Hour, (long)value.Minute, (long)value.Second }
    };

    private object Invoke(string module, string method, object[] args)
    {
        switch (module, method)
        {
            case ("c", "c"):
                throw new ErlangCompilationRequested();
            case ("file", "open"):
                return Open(Characters(args[0]), args[1]);
            case ("file", "close"):
                ((IDisposable)args[0]).Dispose();

                return "ok";
            case ("file", "write"):
                ((Stream)args[0]).Write(Io(args[1]));

                return "ok";
            case ("file", "read_file_info"):
                // The pass tests only whether the candidate source exists.
                return sources.ContainsKey(Normalize(Characters(args[0])))
                    ? new object[] { "ok", "regular" }
                    : new object[] { "error", "enoent" };
            case ("io", "get_line"):
                return ((StringReader)args[0]).ReadLine() is string line ? Text(line + "\n") : "eof";
            case ("filename", "extension"):
                return Text(Path.GetExtension(Characters(args[0])));
            case ("string", "uppercase"):
                return Text(Characters(args[0]).ToUpperInvariant());
            case ("erlang", "unique_integer"):
                return Interlocked.Increment(ref sequence);
            case ("erlang", "spawn_link"):
                // The database and name server must keep accepting requests
                // while their caller is running. Use the compiler mailbox.
                return Builtin(module, "spawn", args);
            case ("erlang", "apply") when args is [string target, string name, var parameters]
                && Asn1Exports.HasModule(target):
                return Asn1Exports.Call(target, name, Each(parameters).ToArray());
            case ("gen_server", "start_link") when args[0] is string owner:
                object[] start = (object[])(Asn1Exports.Call(owner, "init", [args[1]]));

                return new object[] { "ok", new Server(owner, start[1]) };
            case ("gen_server", "call" or "cast") when args[0] is Server server:
                return server.Dispatch(method, args[1]);
            case ("filelib", "last_modified"):
                string path = Normalize(Characters(args[0]));
                if (databases.ContainsKey(path))
                {
                    return Timestamp(DateTime.MaxValue);
                }

                return sources.ContainsKey(path) || files?.ContainsKey(path) == true
                    ? Timestamp(times?.GetValueOrDefault(path) ?? DateTime.MinValue)
                    : 0L;
            case ("ets", "file2tab"):
                string file = Normalize(Characters(args[0]));
                if (!databases.TryGetValue(file, out var snapshot))
                {
                    if (files is null || !files.TryGetValue(file, out var bytes))
                    {
                        return new object[] { "error", "enoent" };
                    }

                    snapshot = Asn1Database.Read(bytes);
                    if (snapshot is null)
                    {
                        return new object[] { "error", "badfile" };
                    }
                }

                object id = new object();
                Current!.Tables.Add(id, snapshot.Snapshot());

                return new object[] { "ok", id };
            case ("ets", "tab2file"):
                // ASN.1 intermediate tables are scoped to the virtual tree.
                databases[Normalize(Characters(args[1]))] = Current!.Tables[args[0]].Snapshot();

                return "ok";
            case ("file", "rename"):
                if (!databases.TryRemove(Normalize(Characters(args[0])), out var table))
                {
                    return new object[] { "error", "enoent" };
                }

                databases[Normalize(Characters(args[1]))] = table;

                return "ok";
            default:
                return PassExports.IsExported(module, method, args.Length)
                    ? PassExports.Call(module, method, args)
                    : Builtin(module, method, args);
        }
    }

    public void Dispose()
    {
        foreach (var output in outputs.Values)
        {
            output.Dispose();
        }
    }
}
