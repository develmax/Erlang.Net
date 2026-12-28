using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

int[] sizes = Environment.GetEnvironmentVariable("TUPLE_ALLOCATION_PROFILE") == "1"
    ? [4, 16, 128, 256, 512, 1024, 2048]
    : [4, 16, 64, 127, 233, 256, 512];
var data = Path.GetFullPath(args[0]);
var image = File.ReadAllBytes(Path.Combine(data, "tuple_alias.beam"));
var facet = File.ReadAllBytes(Path.Combine(data, "erts_debug.beam"));
if (Convert.ToHexString(SHA256.HashData(facet)) != "94185B35536AC2E14DE33DD04B19DEBDC83D6BE8CD27693FB9BB92FF5D3D63B0")
    throw new InvalidDataException();
var selection = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.BeamWithRegistryImports("erts_debug",facet,["erlang"]),
    RuntimeModuleSelection.BeamWithRegistryImports("tuple_alias",image,["erlang","erts_debug"])]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 }, CancellationToken.None);

async ValueTask<Term> Receive(ProcessContext c) => await c.ReceiveAsync<Term>(x => x, TimeSpan.FromSeconds(30)) ?? throw new TimeoutException();
int errors = 0, trials = 0;
Exception? failure = null;
var actor = runtime.Spawn(async c =>
{
    try
    {
        foreach (string mode in args.Skip(1))
            foreach (int n in sizes)
            {
                long alloc = GC.GetTotalAllocatedBytes(true);
                var timer = Stopwatch.StartNew();
                var handle = (TupleTerm)await runtime.Modules.Call(
                    c,
                    "erlang",
                    "spawn_opt",
                    A("tuple_alias"),
                    A("run"),
                    List(c.Self, I(n), A(mode)),
                    List(A("monitor"))
                );
                var pid = (Pid)handle.Items[0];
                var monitor = (ReferenceTerm)handle.Items[1];
                Term result = await Receive(c);
                bool ok = result.Equals(Tuple(A("ok"), I(n)));
                Term down = ok ? await Receive(c) : result;
                if (!ok || !down.Equals(Tuple(
                    A("DOWN"),
                    monitor,
                    A("process"),
                    pid,
                    A("normal")
                )))
                {
                    errors++;
                    Console.WriteLine($"{mode} {n} failed {down.ToString()![..Math.Min(130, down.ToString()!.Length)]}");
                    break;
                }
                Console.WriteLine($"{mode} {n} OK {timer.Elapsed.TotalMilliseconds:F3} {GC.GetTotalAllocatedBytes(true) - alloc}");
                trials++;
            }
    }
    catch (Exception e)
    {
        failure = e;
    }

    return Nil.Value;
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromMinutes(5));
if (failure != null) throw failure;
if (!exit.Equals(A("normal"))) throw new Exception(exit.ToString());
return errors == 0 && trials == 7 * (args.Length - 1) ? 0 : 1;
