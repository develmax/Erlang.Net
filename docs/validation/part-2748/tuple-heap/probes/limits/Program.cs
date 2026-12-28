using System.Diagnostics;
using Erlang;
using static Erlang.Term;

var folder = Path.GetFullPath(args[0]);
var image = File.ReadAllBytes(Path.Combine(folder, "tuple_heap.beam"));
var modules = new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.BeamWithRegistryImports("tuple_heap",image,["erlang"])]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules,
    new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 },
    CancellationToken.None);

ValueTask<Term> Call(ProcessContext c, string f, params Term[] a) => runtime.Modules.Call(
    c,
    "erlang",
    f,
    a
);
async ValueTask<Term> Receive(ProcessContext c) =>
    await c.ReceiveAsync<Term>(v => v, TimeSpan.FromSeconds(10)) ?? throw new TimeoutException("message");
async ValueTask<Term> Info(ProcessContext c, Pid pid)
{
    var keys = List(
        A("status"),
        A("heap_size"),
        A("total_heap_size"),
        A("stack_size")
    );
    var watch = Stopwatch.StartNew();
    while (watch.Elapsed < TimeSpan.FromSeconds(10))
    {
        var info = await Call(
            c,
            "process_info",
            pid,
            keys
        );
        if (info.Equals(A("undefined")))
            return info;
        var v = Cons.Items(info).Cast<TupleTerm>().Select(t => t.Items[1]).ToArray();
        if (v[0].Equals(A("waiting")))
            return Tuple(v[1], v[2], v[3]);
        await Task.Delay(1);
    }
    throw new TimeoutException("waiting");
}

var expected = Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(folder, args[1] + ".etf"))).Term)
    .Cast<TupleTerm>().ToArray();
var results = new List<Term>();
int mismatches = 0;
Exception? failure = null;
var actor = runtime.Spawn(async c =>
{
    try
    {
        foreach (var row in expected)
        {
            var r = row.Items;
            var h = (TupleTerm)await Call(
                c,
                "spawn_opt",
                A("tuple_heap"),
                r[0],
                List(c.Self, r[1]),
                r[4]
            );
            var pid = (Pid)h.Items[0];
            var reference = (ReferenceTerm)h.Items[1];

            Term Reason(Term msg)
            {
                if (msg is not TupleTerm { Items.Count: 5 } t ||
                    !msg.Equals(Tuple(
                        A("DOWN"),
                        reference,
                        A("process"),
                        pid,
                        t.Items[4]
                    )))
                    throw new Exception($"unexpected {msg}");

                return t.Items[4];
            }
            var message = await Receive(c);
            Term actual;
            if (!message.Equals(A("ready")))
                actual = Reason(message);
            else
            {
                var stats = await Info(c, pid);
                runtime.Send(pid, A("check"));
                var result = await Receive(c);
                if (!result.Equals(A("done")))
                    actual = Tuple(A("after_ready"), Reason(result));
                else
                {
                    var reason = Reason(await Receive(c));
                    if (!reason.Equals(A("normal")))
                        throw new Exception($"after_done {reason}");
                    actual = stats;
                }
            }
            results.Add(Tuple(
                r[0],
                r[1],
                r[2],
                r[3],
                r[4],
                actual
            ));
            bool same = actual.Equals(r[5]);
            if (!same)
                mismatches++;
            Console.WriteLine($"{r[0]} {r[1]} {r[2]} {r[3]} {r[5]} {actual} {(same ? "OK" : "DIFF")}");
        }
    }
    catch (Exception error)
    {
        failure = error;
    }

    return Nil.Value;
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromMinutes(2));
if (failure != null) throw failure;
if (!exit.Equals(A("normal"))) throw new Exception(exit.ToString());
File.WriteAllBytes(args[2], ExternalTermFormat.Encode(Cons.From(results)));
Console.WriteLine($"rows={results.Count} mismatches={mismatches}");
return results.Count == expected.Length && mismatches == 0 ? 0 : 1;
