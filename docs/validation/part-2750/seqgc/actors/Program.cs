using Erlang;
using static Erlang.Term;
using System.Security.Cryptography;

if (args.Length != 6) throw new ArgumentException();
string mode = args[0];
string name = args[1];
string subject = args[2];
string root = Path.GetFullPath(args[3]);
int seconds = int.Parse(args[4]);
if (mode is not ("managed" or "beam")) throw new ArgumentException(mode);
if (subject != "seq_driver" || args[5] is not ("reserve" or "normal")) throw new ArgumentException(subject);
byte[] Image(string module) => File.ReadAllBytes(Path.Combine(root, module + ".beam"));
string[] managed = ["erlang", "erts_internal"];
var modules = managed.Select(item => RuntimeModuleSelection.Managed(item)).ToList();
modules.Add(mode == "managed" ? RuntimeModuleSelection.Managed("lists")
    : RuntimeModuleSelection.BeamWithRegistryImports("lists", Image("lists"), managed));
modules.Add(RuntimeModuleSelection.BeamWithRegistryImports("seq_sites", Image("seq_sites"), [..managed, "lists"]));
modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(subject, Image(subject), [..managed, "lists", "seq_sites"]));
var startup = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules), startup, CancellationToken.None);
if (!managed.Append("lists").Append("seq_sites").Append(subject).ToHashSet().SetEquals(runtime.LibrarySelection.Modules.Select(module => module.Module)))
    throw new InvalidOperationException("Unexpected module selection.");
foreach (var module in runtime.LibrarySelection.Modules)
{
    Console.Error.WriteLine($"{module.Module} {module.Backend} {module.InputSha256} {string.Join(" ",module.ManagedAssemblies)}");
    bool beam = module.Module == "seq_sites" || module.Module == subject || module.Module == "lists" && mode == "beam";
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
        if (args[5] == "reserve")
        {
            await runtime.Modules.Call(c, "erlang", "process_flag", A("min_heap_size"), I(17731));
            var collected = await runtime.Modules.Call(c, "erlang", "garbage_collect");
            if (!collected.Equals(A("true"))) throw new InvalidDataException(collected.ToString());
            var info = (TupleTerm)await runtime.Modules.Call(c, "erlang", "process_info", c.Self, A("heap_size"));
            var words = ((Integer)info.Items[1]).Value;
            if (words < 17731) throw new InvalidDataException(words.ToString());
            Console.WriteLine($"heap {words}");
        }
        var observed = await runtime.Modules.Call(c, subject, "run", A(name));
        var bytes = ExternalTermFormat.Encode(observed);
        File.WriteAllBytes($"{mode}-{name}.etf", bytes);
        var expectedBytes = File.ReadAllBytes($"otp1-{name}.etf");
        var expected = ExternalTermFormat.Decode(expectedBytes);
        var actual = ExternalTermFormat.Decode(bytes);
        Console.WriteLine($"actual {actual}");
        Console.WriteLine($"expected {expected}");
        Console.WriteLine($"same-encoding {bytes.AsSpan().SequenceEqual(expectedBytes)}");
        var check = await runtime.Modules.Call(c, subject, "check", observed);
        if (!A("ok").Equals(check)) throw new InvalidOperationException(check.ToString());
        if (!expected.Equals(actual)) throw new InvalidDataException("OTP term differs.");
        result.TrySetResult(A("ok"));
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
        result.TrySetException(error);
    }
    return A("ok");
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(seconds));
if (!exit.Equals(A("normal"))) throw new InvalidOperationException($"{name} exit {exit}");
var verdict = await result.Task.WaitAsync(TimeSpan.FromSeconds(2));
if (!verdict.Equals(A("ok"))) throw new InvalidOperationException($"{name}: {verdict}");
Console.WriteLine($"{name} ok");
