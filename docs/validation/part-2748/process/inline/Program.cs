using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

if (args.Length != 2) throw new ArgumentException();
var name = args[0];
var folder = Path.GetFullPath(args[1]);
const string probe = "in_place_probe";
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
if (name is "reload_tail" or "reload_last")
{
    var deadline = TimeSpan.FromSeconds(8);
    var outcome = new TaskCompletionSource<(bool Retained,bool Released)>(TaskCreationOptions.RunContinuationsAsynchronously);
    var observer = runtime.Spawn(async parent =>
    {
        try
        {
            var ready = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
            string entry = name == "reload_tail" ? "tail" : "direct";
            Term[] values = name == "reload_tail" ? [] : [parent.Self, A("tok")];
            var worker = runtime.Spawn(async context =>
            {
                ready.TrySetResult(context);
                var value = await runtime.Modules.Call(context, probe, entry, values);
                if (!value.Equals(A("ok"))) throw new InvalidOperationException(value.ToString());
                return value;
            });
            var child = await ready.Task.WaitAsync(deadline);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                var status = await runtime.Modules.Call(parent, "erlang", "process_info", worker.Pid, A("status"));
                if (status.Equals(Tuple(A("status"),A("waiting")))) break;
                if (watch.Elapsed > deadline) throw new TimeoutException(name);
                await Task.Delay(1);
            }
            if (runtime.Modules.HasOldCode(probe)) throw new InvalidOperationException("unexpected old image");
            var replacement = runtime.Modules.PrepareBeamWithRegistryImports(image);
            if (runtime.Modules.PublishPreparedBeam(replacement).Status != BeamPublicationStatus.Published)
                throw new InvalidOperationException("publish");
            bool retained = runtime.Modules.IsExecutingOldCode(child, probe);
            runtime.Send(child.Self, A("wake"));
            var reason = await worker.Completion.WaitAsync(deadline);
            if (!reason.Equals(A("normal"))) throw new InvalidOperationException(reason.ToString());
            bool released = !runtime.Modules.IsExecutingOldCode(child, probe);
            Console.WriteLine($"retained {retained}, released {released}");
            outcome.TrySetResult((retained,released));
        }
        catch (Exception error)
        {
            outcome.TrySetException(error);
        }
        return A("ok");
    });
    var observerExit = await observer.Completion.WaitAsync(TimeSpan.FromSeconds(25));
    if (!observerExit.Equals(A("normal"))) throw new InvalidOperationException(observerExit.ToString());
    var outcomePair = await outcome.Task.WaitAsync(deadline);
    var control = Tuple(A(outcomePair.Retained ? "true" : "false"), A(outcomePair.Released ? "true" : "false"));
    File.WriteAllBytes($"mixed-{name}.etf", ExternalTermFormat.Encode(control));
    var expected = ExternalTermFormat.Decode(File.ReadAllBytes($"otp1-{name}.etf"));
    if (!outcomePair.Retained || !outcomePair.Released || !expected.Equals(control)) throw new InvalidOperationException($"{name} expected {expected}");
    Console.WriteLine($"exact {name} True");
    Console.WriteLine($"{name} ok");
    return;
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
