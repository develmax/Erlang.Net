using System.Collections;
using System.Diagnostics;
using Erlang.Differential;
using static Erlang.Term;
using static Erlang.Tests.ProcLibHibernateLimitNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;
using QueueCase = Erlang.Tests.ProcLibQueuedHibernateNames;

namespace Erlang.Tests;

internal static class ProcLibHibernateAdmissionChecks
{
    internal static async Task Run()
    {
        using var guest = GeneratedModuleCompiler.Compile(GuestSource, GuestFile);
        await using var runtime = new ProcessRuntime(1);
        guest.Definition.Register(runtime.Modules);
        foreach (int limit in new[] { 252, 253, 254, 255, 0 })
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async parent =>
            {
                await Check(parent, limit);

                return true;
            });
        }
    }

    private static async Task Check(ProcessContext parent, int limit)
    {
        var timeout = TimeSpan.FromSeconds(10);
        var runtime = parent.Runtime;

        async Task<Term> Receive() => await parent.ReceiveAsync<Term>(value => value, timeout) ?? throw new TimeoutException(Failure);

        ValueTask<Term> Bif(string name, params Term[] args) => runtime.Modules.Call(
            parent,
            Guard.ErlangModule,
            name,
            args
        );
        var max = new MapTerm([new(A(Size), I(limit)), new(A(Logger), A(False)), new(A(Arena.Kill), A(Collector.True))]);
        var options = List(A(Guard.MonitorTag), Tuple(A(Minimum), I(233)), Tuple(A(Maximum), max));
        var result = (TupleTerm)await Bif(
            Guard.SpawnOpt,
            A(GuestName),
            A(Guard.Worker),
            List(parent.Self),
            options
        );
        var pid = (Pid)result.Items[0];
        var monitor = result.Items[1];
        Equal(A(Arena.Ready), await Receive());
        runtime.Send(pid, A(Guard.Start));
        var fields = List(
            A(Hibernation.Status),
            A(Hibernation.Current),
            A(Arena.HeapSize),
            A(Arena.Total)
        );
        var asleep = List(
            Tuple(A(Hibernation.Status), A(Guard.Waiting)),
            Tuple(A(Hibernation.Current), Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(3))),
            Tuple(A(Arena.HeapSize), I(13)),
            Tuple(A(Arena.Total), I(13))
        );
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var current = await Bif(Guard.ProcessInfo, pid, fields);
            if (current.Equals(asleep)) break;
            if (current.Equals(A(Guard.Undefined))) throw new InvalidOperationException($"{Failure} {limit} {await Receive()}");
            if (watch.Elapsed > timeout) throw new TimeoutException($"{Failure} {limit} {current}");
            await Task.Delay(1);
        }
        ProcessContext child;
        lock (Field(runtime, RuntimeGate)!)
            child = ((Dictionary<Pid, ProcessContext>)Field(runtime, Processes)!)[pid];
        object heap = Property(child, Collector.Heap);
        object gate = Property(heap, Collector.HeapGate);
        object suspended;
        object source;
        long identity;

        Term Read(object block, int slot) => (Term)Call(
            heap,
            Collector.Read,
            block,
            slot
        )!;
        lock (gate)
        {
            // Identify the original [Parent] cons independently of its current
            // offset. Each of the three outer list cells has a different head.
            var blocks = (IDictionary)Field(heap, Collector.Blocks)!;
            suspended = blocks.Values.Cast<object>().Single(block =>
                !(bool)Property(block, Metadata) && Read(block, 0).Equals(parent.Self));
            Equal(Nil.Value, Read(suspended, 1));
            source = Property(suspended, Slab);
            identity = (long)Property(suspended, Collector.Identity);
        }
        runtime.Send(pid, A(Arena.Wake));
        bool survives = limit == 0 || limit >= 253;
        if (survives)
        {
            Equal(A(QueueCase.Awake), await Receive());
            lock (gate)
            {
                var blocks = (IDictionary)Field(heap, Collector.Blocks)!;
                Require(ReferenceEquals(suspended, blocks[identity]));
                Require(((HashSet<long>)Field(heap, OldBlocks)!).Contains(identity));
                Equal(parent.Self, Read(suspended, 0));
                Equal(Nil.Value, Read(suspended, 1));
                if (limit == 0)
                {
                    Require(!ReferenceEquals(source, Property(suspended, Slab)));
                    Require(ReferenceEquals(Field(heap, Promotion), Property(suspended, Slab)));
                    Require((bool)Property(Property(source, Cells), Disposed));
                }
            }
            runtime.Send(pid, A(Guard.Release));
        }
        var reason = A(survives ? Guard.Normal : Arena.Killed);
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            monitor,
            A(Guard.Process),
            pid,
            reason
        ), await Receive());
        watch.Restart();
        while ((long)Property(heap, Arena.Capacity) != 0)
        {
            if (watch.Elapsed > timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
        Refused(() => Read(suspended, 0));

        void Equal(Term expected, Term observed)
        {
            if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {limit} {expected} {observed}");
        }
    }
}
