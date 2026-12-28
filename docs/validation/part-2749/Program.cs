using System.Diagnostics;
using Erlang;
using static Erlang.Term;

var folder = Path.GetFullPath(args[0]);
var image = File.ReadAllBytes(Path.Combine(folder, PromotionNames.Image));
var modules = new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed(PromotionNames.RuntimeModule),
    RuntimeModuleSelection.BeamWithRegistryImports(PromotionNames.Module, image, [PromotionNames.RuntimeModule])
]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules,
    new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 },
    CancellationToken.None);

ValueTask<Term> Call(ProcessContext c, string f, params Term[] a) => runtime.Modules.Call(
    c,
    PromotionNames.RuntimeModule,
    f,
    a
);
async ValueTask<Term> Receive(ProcessContext c) =>
    await c.ReceiveAsync<Term>(v => v, TimeSpan.FromSeconds(10)) ?? throw new TimeoutException(PromotionNames.ReceiveTimeout);
async ValueTask<Term> Info(ProcessContext c, Pid pid)
{
    var keys = List(
        A(PromotionNames.Status),
        A(PromotionNames.Heap),
        A(PromotionNames.Total),
        A(PromotionNames.Stack),
        A(PromotionNames.GarbageCollectionInfo)
    );
    var watch = Stopwatch.StartNew();
    while (watch.Elapsed < TimeSpan.FromSeconds(10))
    {
        var info = await Call(
            c,
            PromotionNames.ProcessInfo,
            pid,
            keys
        );
        if (info.Equals(A(PromotionNames.Missing)))
            return info;
        var v = Cons.Items(info).Cast<TupleTerm>().Select(t => t.Items[1]).ToArray();
        if (v[0].Equals(A(PromotionNames.Waiting)))
        {
            Term Get(string key) => Cons.Items(v[4]).Cast<TupleTerm>()
                .Single(t => t.Items[0].Equals(A(key))).Items[1];
            var location = Tuple(Get(PromotionNames.OldCapacity), Get(PromotionNames.OldSize), Get(PromotionNames.FragmentSize));

            return Tuple(Tuple(v[1], v[2], v[3]), location);
        }
        await Task.Delay(1);
    }
    throw new TimeoutException(PromotionNames.WaitTimeout);
}

var expected = Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(folder, PromotionNames.Samples))).Term)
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
                PromotionNames.Spawn,
                A(PromotionNames.Module),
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
                        A(PromotionNames.Down),
                        reference,
                        A(PromotionNames.ProcessKind),
                        pid,
                        t.Items[4]
                    )))
                    throw PromotionNames.ProtocolFailure(msg);

                return t.Items[4];
            }
            var message = await Receive(c);
            Term actual;
            Term storage = A(PromotionNames.Missing);
            if (!message.Equals(A(PromotionNames.Ready)))
                actual = Reason(message);
            else
            {
                storage = await Info(c, pid);
                // A failing release can exit after sending ready and before
                // the caller can observe a waiting process. Preserve undefined
                // and still check the correlated monitor message.
                var stats = storage is TupleTerm observed ? observed.Items[0] : storage;
                runtime.Send(pid, A(PromotionNames.Resume));
                var result = await Receive(c);
                if (!result.Equals(A(PromotionNames.Done)))
                    actual = Tuple(A(PromotionNames.AfterReady), Reason(result));
                else
                {
                    var reason = Reason(await Receive(c));
                    if (!reason.Equals(A(PromotionNames.Normal)))
                        throw PromotionNames.BadExit(reason);
                    if (storage is not TupleTerm)
                        throw new InvalidOperationException(PromotionNames.SampleFailure);
                    actual = stats;
                }
            }
            results.Add(Tuple(
                r[0],
                r[1],
                r[2],
                r[3],
                r[4],
                actual,
                storage
            ));
            bool same = actual.Equals(r[5]) && storage.Equals(r[6]);
            if (!same)
                mismatches++;
            Console.WriteLine($"{r[0]} {r[1]} {r[2]} {r[3]} {r[5]} {actual} {r[6]} {storage} {(same ? "OK" : "DIFF")}");
        }
    }
    catch (Exception error)
    {
        failure = error;
    }

    return Nil.Value;
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromMinutes(2));
if (failure != null)
    throw failure;
if (!exit.Equals(A(PromotionNames.Normal)))
    throw PromotionNames.BadExit(exit);
using var output = File.Open(args[1], FileMode.CreateNew, FileAccess.Write);
output.Write(ExternalTermFormat.Encode(Cons.From(results)));
Console.WriteLine($"rows={results.Count} mismatches={mismatches}");
return results.Count == expected.Length && mismatches == 0 ? 0 : 1;
