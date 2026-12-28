using Erlang;
using static Erlang.Term;
using System.Security.Cryptography;

if (args.Length != 2) throw new ArgumentException();
var test = args[0];
if (test is not ("messages_in_queue" or "wake_up_and_bif_trap" or "no_heap" or "bad_args" or "undefined_mfa" or "min_heap_size" or "basic" or "dynamic_call")) throw new ArgumentOutOfRangeException(nameof(test));
var root = Path.GetFullPath(args[1]);
byte[] Image(string module) => File.ReadAllBytes(Path.Combine(root, module + ".beam"));
var selected = new List<string> { "erlang", "lists", "erts_internal" };
if (test is "wake_up_and_bif_trap") selected.AddRange(["binary", "unicode_util"]);
if (test is "basic" or "dynamic_call") selected.Add("math");
bool debug = test is "no_heap" or "basic" or "dynamic_call";
bool io = test is "bad_args" or "undefined_mfa" or "min_heap_size" or "basic" or "dynamic_call";
if (debug) selected.AddRange(["gb_trees", "maps"]);
var modules = selected.Select(item => RuntimeModuleSelection.Managed(item)).ToList();
if (test is "wake_up_and_bif_trap")
{
    modules.Add(RuntimeModuleSelection.Managed("unicode", ["lists", "unicode_util"]));
    selected.Add("unicode");
}
void Append(string module)
{
    // The suite's basic and dynamic entries select both the debug and I/O images.
    // The debug image imports io:format/2 before the I/O module is appended here.
    bool requiresIo = module == "net_kernel" || module == "erts_debug" && io;
    string[] imports = requiresIo ? [..selected, "io"] : selected.ToArray();
    modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(module, Image(module), imports));
    selected.Add(module);
}
if (debug) Append("erts_debug");
if (io)
{
    Append("net_kernel");
    Append("io");
}
Append("hibernate_SUITE");
var startup = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules), startup, CancellationToken.None);
if (!selected.ToHashSet().SetEquals(runtime.LibrarySelection.Modules.Select(module => module.Module))) throw new InvalidOperationException("module selection");
foreach (var module in runtime.LibrarySelection.Modules)
{
    Console.Error.WriteLine($"{module.Module} {module.Backend} {module.InputSha256} {string.Join(" ",module.ManagedAssemblies)}");
    bool beam = module.Module is "hibernate_SUITE" or "erts_debug" or "net_kernel" or "io";
    if (beam)
    {
        if (module.Backend != RuntimeModuleBackend.Beam || !string.Equals(module.InputSha256, Convert.ToHexString(SHA256.HashData(Image(module.Module))), StringComparison.OrdinalIgnoreCase))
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
        result.TrySetResult(await runtime.Modules.Call(c, "hibernate_SUITE", test, Nil.Value));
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
if (!exit.Equals(A("normal"))) throw new InvalidOperationException($"{test} exit {exit}");
var observed = await result.Task.WaitAsync(TimeSpan.FromSeconds(2));
var expected = A(test is "no_heap" or "wake_up_and_bif_trap" ? "true" : "ok");
if (!observed.Equals(expected)) throw new InvalidOperationException($"{test} expected {expected} got {observed}");
Console.WriteLine($"{test} {observed}");
