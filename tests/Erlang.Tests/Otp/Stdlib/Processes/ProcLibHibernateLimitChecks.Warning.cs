using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using static Erlang.Term;
using static Erlang.Tests.ProcLibHibernateLimitNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using QueueCase = Erlang.Tests.ProcLibQueuedHibernateNames;

namespace Erlang.Tests;

internal static partial class ProcLibHibernateLimitChecks
{
    internal static async Task Warning()
    {
        await using var runtime = await Create();
        var children = new ConcurrentQueue<ProcessContext>();
        runtime.Modules.Register(
            Worker,
            Guard.Worker,
            2,
            async (child, args) =>
        {
            children.Enqueue(child);
            if (args[1] is MapTerm map)
                await Bif(
                    child,
                    Guard.ProcessFlag,
                    A(Maximum),
                    map
                );
            runtime.Send((Pid)args[0], A(Arena.Ready));
            Equal(A(Guard.Start), await Receive(child));

            return await runtime.Modules.Call(
                child,
                Guard.ProcLib,
                Guard.Hibernate,
                A(Worker),
                A(Arena.Wake),
                List(args[0])
            );
        }
        );
        runtime.Modules.Register(
            Worker,
            Arena.Wake,
            1,
            async (child, args) =>
        {
            runtime.Send((Pid)args[0], A(QueueCase.Awake));
            Equal(A(Arena.Wake), await Receive(child));
            Equal(A(Guard.Release), await Receive(child));

            return A(Guard.Normal);
        }
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(parent => Bif(
            parent,
            SystemFlag,
            A(SystemLogger),
            parent.Self
        ).AsTask());
        await actor.InvokeAsync(VerifyProvenance);
        await CheckOrdinaryNotices(runtime, actor);
        foreach (int threshold in new[] { 0, 24 })
            foreach (bool kill in new[] { true, false })
                foreach (bool log in new[] { false, true })
                    foreach (bool shared in new[] { true, false })
                        foreach (int limit in new[] { 233, 245, 246, 252, 253, 258 })
                        {
                            try
                            {
                                await actor.InvokeAsync(async parent =>
                                {
                                    await Observe(
                                        parent,
                                        children,
                                        limit,
                                        threshold,
                                        kill,
                                        log,
                                        shared
                                    );

                                    return true;
                                });
                            }
                            catch (Exception error)
                            {
                                throw new InvalidOperationException($"{Failure} {limit} {threshold} {kill} {log} {shared}", error);
                            }
                        }
        Require(children.IsEmpty);
        runtime.AssertManagedOnly();
    }

    private static async Task<bool> VerifyProvenance(ProcessContext parent)
    {
        var policy = new MapTerm([new(A(Size), I(233)), new(A(Arena.Kill), A(False)),
            new(A(Logger), A(False)), new(A(Shared), A(False))]);
        var earlier = await Bif(
            parent,
            SystemFlag,
            A(Maximum),
            policy
        );
        try
        {
            await using var actor = new RuntimeNodeFoundationHostActor(parent.Runtime);

            return await actor.InvokeAsync(async child =>
            {
                bool Chosen() => (bool)Property(child, ExplicitWarning);
                Require(!Chosen());
                Equal(policy, await Bif(
                    child,
                    Guard.ProcessFlag,
                    A(Maximum),
                    policy
                ));
                Require(Chosen());
                Equal(policy, await Bif(
                    child,
                    Guard.ProcessFlag,
                    A(Maximum),
                    I(233)
                ));
                Require(!Chosen());
                Equal(policy, await Bif(
                    child,
                    Guard.ProcessFlag,
                    A(Maximum),
                    new MapTerm([new(A(Size), I(233))])
                ));
                Require(!Chosen());

                return true;
            });
        }
        finally
        {
            Equal(policy, await Bif(
                parent,
                SystemFlag,
                A(Maximum),
                earlier
            ));
        }
    }

    private static async Task Observe(
        ProcessContext parent,
        ConcurrentQueue<ProcessContext> children,
        int limit,
        int threshold,
        bool kill,
        bool log,
        bool shared
    )
    {
        Term Flag(bool value) => A(value ? Collector.True : False);
        var max = new MapTerm([new(A(Size), I(limit)), new(A(Logger), Flag(log)),
            new(A(Arena.Kill), Flag(kill)), new(A(Shared), Flag(shared))]);
        var options = new List<Term> { A(Guard.MonitorTag), Tuple(A(Minimum), I(233)), Tuple(A(Threshold), I(threshold)) };
        // Exercise both creation and later process_flag installation.
        bool change = shared;
        if (!change) options.Add(Tuple(A(Maximum), max));
        var handle = (TupleTerm)await Bif(
            parent,
            Guard.SpawnOpt,
            A(Worker),
            A(Guard.Worker),
            List(parent.Self, change ? max : Nil.Value),
            Cons.From(options)
        );
        var pid = (Pid)handle.Items[0];
        var monitor = handle.Items[1];
        Equal(A(Arena.Ready), await Receive(parent));
        if (!children.TryDequeue(out var child)) throw new InvalidOperationException(Failure);
        Equal(pid, child.Self);
        var heap = Property(child, Collector.Heap);
        var gate = Property(heap, Collector.HeapGate);
        parent.Runtime.Send(pid, A(Guard.Start));
        var sleep = await Snapshot(parent, pid, true);
        Require((bool)Property(child, ExplicitWarning) == !kill);
        Equal(I(13), FieldValue(sleep, Arena.HeapSize));
        Equal(I(13), FieldValue(sleep, Arena.Total));
        Equal(max, FieldValue(FieldValue(sleep, QueueCase.Collection), Maximum));
        object compact;
        lock (gate)
            compact = ((IEnumerable)Field(heap, Slabs)!).Cast<object>().Single();
        var before = await Gc(parent);
        parent.Runtime.Send(pid, A(Arena.Wake));
        bool major = threshold == 0;
        int peak = major ? 246 : 253;
        bool rejected = kill && limit < peak;
        if (log && limit < peak)
        {
            var message = await Receive(parent);
            if (message is not TupleTerm { Items: [Atom { Name: Log }, Atom { Name: Error }, _, var args, MapTerm] })
                throw new InvalidOperationException($"{Failure} {message}");
            var values = Cons.Items(args).ToArray();
            Require(values.Length == 8);
            Equal(pid, values[0]);
            Equal(I(limit), values[1]);
            Equal(I(peak), values[2]);
            Equal(Flag(kill), values[3]);
            Equal(Flag(log), values[4]);
            Equal(I(1), values[5]);
            Equal(I(246), FieldValue(values[6], Arena.Block));
            Equal(I(major ? 0 : 12), FieldValue(values[6], OldHeapBlock));
        }
        // All notice and non-notice cases pass through the same mailbox.
        // A duplicate or a silent cancellation fails the next exact match.
        bool interrupt = !kill && shared && limit == 233;
        if (!rejected)
        {
            Equal(A(QueueCase.Awake), await Receive(parent));
            var awake = await Snapshot(parent, pid, false);
            Equal(I(233), FieldValue(awake, Arena.HeapSize));
            Equal(I(major ? 233 : 245), FieldValue(awake, Arena.Total));
            var gc = FieldValue(awake, QueueCase.Collection);
            Equal(max, FieldValue(gc, Maximum));
            Equal(I(major ? 0 : 1), FieldValue(gc, QueueCase.Minor));
            if (!major)
            {
                lock (gate)
                {
                    var old = Field(heap, Promotion)!;
                    var young = ((IEnumerable)Field(heap, Slabs)!).Cast<object>().Single(slab => !ReferenceEquals(slab, old));
                    Require(ReferenceEquals(old, compact) == (limit < 258));
                    Require((int)Property(Property(young, Cells), Length) == 233);
                    var oldBuffer = Property(old, Cells);
                    Require((int)Property(oldBuffer, Length) == 12);
                    Require((int)Property(oldBuffer, Roots) == 2);
                    Require((int)Property(old, FreeWords) == 10);
                    Require(!(bool)Property(oldBuffer, Disposed));
                }
            }
            var after = await Gc(parent);
            Require(after.Count == before.Count + 1 && after.Words == before.Words + 6);
            if (interrupt)
                Equal(Flag(true), await Bif(
                    parent,
                    Exit,
                    pid,
                    A(Arena.Kill)
                ));
            else
                parent.Runtime.Send(pid, A(Guard.Release));
        }
        var reason = A(rejected || interrupt ? Arena.Killed : Guard.Normal);
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            monitor,
            A(Guard.Process),
            pid,
            reason
        ), await Receive(parent));
        if (rejected) Require(await Gc(parent) == before);
        var wait = Stopwatch.StartNew();
        while ((long)Property(heap, Arena.Capacity) != 0)
        {
            if (wait.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
        Require((bool)Property(Property(compact, Cells), Disposed));
    }
}
