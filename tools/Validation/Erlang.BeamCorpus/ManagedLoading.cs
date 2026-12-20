using System.Runtime.Loader;
using System.Text.Json;
using Erlang;
using Erlang.Compiler;

internal static class ManagedLoading
{
    private static readonly Dictionary<string, string> Samples = new()
    {
        ["queue"] = "reverse",
        ["gb_trees"] = "lookup",
        ["gb_sets"] = "is_element",
        ["ordsets"] = "union"
    };

    private static Term[] Arguments(string name)
    {
        var a = Term.A("a");
        var b = Term.A("b");
        var c = Term.A("c");
        var nil = Term.A("nil");
        return name switch
        {
            "queue" => [Term.Tuple(Cons.From([c]), Cons.From([a, b]))],
            "gb_trees" => [b, Term.Tuple(new Integer(1), Term.Tuple(b, c, nil, nil))],
            "gb_sets" => [b, Term.Tuple(new Integer(1), Term.Tuple(b, nil, nil))],
            "ordsets" => [Cons.From([a, c]), Cons.From([b, c])],
            _ => throw new ArgumentException(name)
        };
    }

    // Large generated static constructors can exceed the Windows main
    // thread stack. Reserve the same stack size as the source compiler.
    private const int InitializationStackBytes = 64 * 1024 * 1024;

    private static Task<ModuleDefinition> InitializeAsync(Type type)
    {
        var result = new TaskCompletionSource<ModuleDefinition>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                result.SetResult((ModuleDefinition)type.GetProperty("Definition")!.GetValue(null)!);
            }
            catch (Exception error)
            {
                result.SetException(error);
            }
        }, InitializationStackBytes) { IsBackground = true };
        worker.Start();
        return result.Task;
    }

    internal static async Task<int> CheckAsync(string directory)
    {
        int loaded = 0;
        int executed = 0;
        var queue = File.ReadAllLines(Path.Combine(directory, "queue.txt"));
        using var output = File.CreateText(Path.Combine(directory, "initialization.jsonl"));
        foreach (string target in queue)
        {
            var context = new AssemblyLoadContext(null, isCollectible: true);
            string name = Path.GetFileNameWithoutExtension(target);
            string? error = null;
            bool initialized = false;
            string? value = null;
            Samples.TryGetValue(name, out var function);
            try
            {
                string path = Path.Combine(directory, "report.json.assemblies", Path.ChangeExtension(target, ".dll"));
                var assembly = context.LoadFromAssemblyPath(path);
                var type = assembly.GetExportedTypes().Single(t => t.Namespace == "Erlang.Generated");
                var module = await InitializeAsync(type);
                if (module.Name != name)
                    throw new InvalidDataException(module.Name);
                initialized = true;
                loaded++;
                if (function is not null)
                {
                    await using var runtime = new ProcessRuntime();
                    // Invoke this definition directly. Runtime defaults may already
                    // provide an implementation with the same module name.
                    if (module.OnLoadFunction is not null)
                        throw new InvalidOperationException("Sample requires on_load");
                    var process = runtime.Spawn(async caller =>
                    {
                        var term = await Execution.InvokeAsync(module, function, caller, Arguments(name));
                        value = Convert.ToBase64String(ExternalTermFormat.Encode(term));
                        return Term.A("ok");
                    });
                    if (await process.Completion.WaitAsync(TimeSpan.FromSeconds(15)) is not Atom { Name: "normal" }
                        || value is null)
                        throw new InvalidOperationException("Sample execution failed");
                    executed++;
                }
            }
            catch (Exception exception)
            {
                error = exception.ToString();
            }
            finally
            {
                context.Unload();
            }
            output.WriteLine(JsonSerializer.Serialize(new { target, initialized, function, value, error }));
            output.Flush();
        }
        Console.WriteLine($"Initialized {loaded}/{queue.Length}, executed {executed}/{Samples.Count}");
        return loaded == queue.Length && executed == Samples.Count ? 0 : 1;
    }
}
