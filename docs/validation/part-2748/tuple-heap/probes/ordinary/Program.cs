using System.Diagnostics;
using Erlang;
using static Erlang.Term;

var data = Path.GetFullPath(args[0]);
const string module = "tuple_heap";
var image = File.ReadAllBytes(Path.Combine(data, module + ".beam"));
var selection = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.BeamWithRegistryImports(module,image,["erlang"])]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 }, CancellationToken.None);

ValueTask<Term> Call(ProcessContext c, string f, params Term[] args) => runtime.Modules.Call(
    c,
    "erlang",
    f,
    args
);
async ValueTask<Term> Receive(ProcessContext c) => await c.ReceiveAsync<Term>(x => x, TimeSpan.FromSeconds(10)) ?? throw new TimeoutException();
async ValueTask<Term> Read(ProcessContext c, Pid pid)
{
    var keys = List(
        A("status"),
        A("heap_size"),
        A("total_heap_size"),
        A("stack_size")
    );
    var watch = Stopwatch.StartNew();
    while (true)
    {
        var current = await Call(
            c,
            "process_info",
            pid,
            keys
        );
        if (current.Equals(A("undefined")))
            throw new Exception("dead");
        var values = Cons.Items(current).Cast<TupleTerm>().Select(t => t.Items[1]).ToArray();
        if (values[0].Equals(A("waiting")))
            return Tuple(values[1], values[2], values[3]);
        if (watch.Elapsed > TimeSpan.FromSeconds(10))
            throw new TimeoutException($"failed waiting for child {current}");
        await Task.Delay(1);
    }
}

var expected = Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(data, args[1] + ".etf"))).Term).Cast<TupleTerm>().ToArray();
var results = new List<Term>();
int mismatches = 0, split = 0;
Exception? failure = null;
var actor = runtime.Spawn(async c =>
{
    try
    {
        foreach (var row in expected)
        {
            var function = (Atom)row.Items[0];
            var n = row.Items[1];
            var opts = List(A("monitor"), Tuple(A("min_heap_size"), I(233)));
            var handle = (TupleTerm)await Call(
                c,
                "spawn_opt",
                A(module),
                function,
                List(c.Self, n),
                opts
            );
            var pid = (Pid)handle.Items[0];
            var monitor = (ReferenceTerm)handle.Items[1];

            async Task Expect(Term expected)
            {
                var message = await Receive(c);
                if (!expected.Equals(message))
                    throw new Exception($"case {function.Name}/{n} expected {expected} got {message}");
            }
            await Expect(A("ready"));
            var observed = (TupleTerm)await Read(c, pid);
            runtime.Send(pid, A("check"));
            await Expect(A("done"));
            await Expect(Tuple(
                A("DOWN"),
                monitor,
                A("process"),
                pid,
                A("normal")
            ));
            results.Add(Tuple(function, n, observed));
            if (!observed.Equals(row.Items[2]))
                mismatches++;
            if (!observed.Items[0].Equals(observed.Items[1]))
                split++;
            Console.WriteLine($"{function.Name} {n} {row.Items[2]} {observed} {(observed.Equals(row.Items[2]) ? "OK" : "DIFF")}");
        }
    }
    catch (Exception error)
    {
        failure = error;
    }

    return Nil.Value;
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromMinutes(12));
if (failure != null) throw failure;
if (!exit.Equals(A("normal"))) throw new Exception(exit.ToString());
File.WriteAllBytes(Path.Combine(data, args[2] + ".etf"), ExternalTermFormat.Encode(Cons.From(results)));
Console.WriteLine($"rows={results.Count} mismatches={mismatches} split={split}");
return results.Count == expected.Length && mismatches == 0 ? 0 : 1;
