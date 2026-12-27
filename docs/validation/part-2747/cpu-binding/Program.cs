using Erlang;
using static Erlang.Term;

if (!OperatingSystem.IsWindows() || Environment.ProcessorCount != 4)
    throw new InvalidOperationException("Requires a four-scheduler Windows process.");
string lane = args[0];
string data = Path.GetFullPath(args[1]);
bool strict = lane == "strict";
if (!strict && lane != "beam")
    throw new ArgumentException(lane);
void Check(bool condition, string text)
{
    if (!condition) throw new InvalidOperationException($"{lane} {text}");
}
void Equal(Term expected, Term actual)
{
    Check(expected.Equals(actual), $"expected {expected}, got {actual}");
}

const string module = "topology_protocol";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] { data, AppContext.BaseDirectory })
        Check(!Directory.EnumerateFiles(path, "*.beam", SearchOption.AllDirectories).Any(), "BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll")), "engine");
}
var selection = strict
    ? new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang")])
    : new RuntimeLibrarySelection([RuntimeModuleSelection.BeamWithRegistryImports(module,
        File.ReadAllBytes(Path.Combine(data, module + ".beam")), [])]);
var reference = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data, "reference.etf")));
var rows = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { ManagedOnly = strict }, CancellationToken.None);
Check(vm.ActorDispatchCapacity == 4 && rows.Length == 41, "fixture shape");
var source = vm.LibrarySelection.Modules.Single();
Check(strict ? source is { Module: "erlang", Backend: RuntimeModuleBackend.Managed, InputSha256: null }
    : source is { Module: module, Backend: RuntimeModuleBackend.Beam, InputSha256: not null }, "source");
var actual = new List<Term>();
Exception? failure = null;
Term detected = Nil.Value;
var masks = new List<(int Step, int Scheduler, uint Current, nuint Mask)>();
var actor = vm.Spawn(async context =>
{
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
    ValueTask<Term> Bif(string name, params Term[] args) => vm.Modules.Call(context, "erlang", name, args);
    ValueTask<Term> Call(string name, params Term[] args) => vm.Modules.Call(context, strict ? "erlang" : module, name, args);
    async Task<int> Move(int target)
    {
        await Bif("process_flag", A("scheduler"), I(target));
        for (int attempt = 0; attempt < 100; attempt++)
        {
            await Task.Yield();
            var now = (Integer)await Bif("system_info", A("scheduler_id"));
            if (now.Value == target) return target;
            await Task.Delay(1);
        }

        throw new TimeoutException($"worker {target}");
    }

    try
    {
        await Bif("system_flag", A("system_logger"), A("undefined"));
        detected = await Call("system_info", Tuple(A("internal_cpu_topology"), A("detected")));
        Equal(reference.Items[0], detected);
        var original = new nuint[4];
        for (int i = 0; i < 4; i++)
        {
            await Move(i + 1);
            original[i] = PhysicalCpu.Read().Mask;
        }
        await Move(1);
        int online = 4;
        bool blocked = false;
        foreach (var row in rows)
        {
            var key = (Atom)row.Items[0];
            Term value = row.Items[1];
            Term response;
            try
            {
                response = Tuple(A("ok"), await Call("system_flag", key, value));
            }
            catch (ErlangException error)
            {
                response = Tuple(A("error"), error.Reason);
            }
            Equal(row.Items[2], response);
            if (key.Name == "schedulers_online") online = (int)((Integer)value).Value;
            if (key.Name == "multi_scheduling") blocked = ((Atom)value).Name.StartsWith("block", StringComparison.Ordinal);
            Term order = await Call("system_info", A("scheduler_bind_type"));
            Equal(row.Items[3], order);
            Term bindings = Nil.Value;
            for (int attempt = 0; attempt < 300; attempt++)
            {
                await Task.Delay(2);
                bindings = await Call("system_info", A("scheduler_bindings"));
                if (bindings.Equals(row.Items[4])) break;
            }
            Equal(row.Items[4], bindings);
            int active = blocked ? 1 : online;
            for (int index = 0; index < active; index++)
            {
                await Move(index + 1);
                var observed = PhysicalCpu.Read();
                var item = ((TupleTerm)bindings).Items[index];
                if (item is Integer cpu)
                {
                    Check(observed.Mask == ((nuint)1 << (int)cpu.Value), $"worker {index} mask {observed.Mask} expected {cpu}");
                    Check(observed.Current == cpu.Value, $"worker {index} processor {observed.Current} expected {cpu}");
                }
                else
                {
                    Equal(A("unbound"), item);
                    Check(observed.Mask == original[index], $"worker {index} did not restore its mask");
                }
                masks.Add((actual.Count, index + 1, observed.Current, observed.Mask));
            }
            await Move(1);
            actual.Add(Tuple(key, value, response, order, bindings));
        }
        await Bif("process_flag", A("scheduler"), I(0));
    }
    catch (Exception error)
    {
        failure = error;
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    }

    return Nil.Value;
});
Equal(A("normal"), await actor.Completion.WaitAsync(TimeSpan.FromSeconds(120)));
File.WriteAllLines(Path.Combine(data, lane + ".tsv"), masks.Select(x => $"{x.Step}\t{x.Scheduler}\t{x.Current}\t{x.Mask}"));
if (failure is not null) throw new InvalidOperationException($"{lane} failed after {actual.Count} steps", failure);
if (strict) vm.AssertManagedOnly();
Term observedResult = Tuple(detected, Cons.From(actual));
Equal(reference, observedResult);
Check(masks.Count == 156, $"readings {masks.Count}");
File.WriteAllBytes(Path.Combine(data, lane + ".etf"), ExternalTermFormat.Encode(observedResult));
Console.WriteLine($"ok {lane} rows={actual.Count} readings={masks.Count}");
