using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

if (args.Length != 2) throw new ArgumentException();
var name = args[0];
var folder = Path.GetFullPath(args[1]);
const string probe = "seq_probe";
var image = File.ReadAllBytes(Path.Combine(folder, probe + ".beam"));
string[] managed = ["erlang", "lists", "erts_internal"];
var selections = managed.Select(item => RuntimeModuleSelection.Managed(item)).ToList();
selections.Add(RuntimeModuleSelection.BeamWithRegistryImports(probe, image, managed));
var startup = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selections), startup, CancellationToken.None);
if (!managed.Append(probe).ToHashSet().SetEquals(runtime.LibrarySelection.Modules.Select(module => module.Module)))
    throw new InvalidOperationException("Unexpected selection.");
foreach (var module in runtime.LibrarySelection.Modules)
{
    Console.Error.WriteLine($"{module.Module} {module.Backend} {module.InputSha256} {string.Join(" ",module.ManagedAssemblies)}");
    if (module.Module == probe)
    {
        if (module.Backend != RuntimeModuleBackend.Beam || !string.Equals(module.InputSha256, Convert.ToHexString(SHA256.HashData(image)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(module.Module);
    }
    else if (module.Backend != RuntimeModuleBackend.Managed || module.InputSha256 != null)
        throw new InvalidOperationException(module.Module);
}
var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
var actor = runtime.Spawn(async c =>
{
    try
    {
        var observation = await runtime.Modules.Call(c, probe, "run", A(name));
        var data = ExternalTermFormat.Encode(observation);
        File.WriteAllBytes($"mixed-{name}.etf", data);
        Console.WriteLine($"mixed {name} {ExternalTermFormat.Decode(data)}");
        var expected = ExternalTermFormat.Decode(File.ReadAllBytes($"otp1-{name}.etf"));
        Console.WriteLine($"otp1 {name} {expected}");
        Console.WriteLine($"exact {name} {expected.Equals(ExternalTermFormat.Decode(data))}");
        result.TrySetResult(await runtime.Modules.Call(c, probe, "check", observation));
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
        result.TrySetException(error);
    }
    return A("ok");
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(30));
if (!exit.Equals(A("normal"))) throw new InvalidOperationException($"{name} exit {exit}");
var verdict = await result.Task.WaitAsync(TimeSpan.FromSeconds(2));
if (!verdict.Equals(A("ok"))) throw new InvalidOperationException($"{name}: {verdict}");
Console.WriteLine($"{name} ok");
