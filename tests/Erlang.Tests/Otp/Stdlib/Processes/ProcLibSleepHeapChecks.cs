using System.Diagnostics;
using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.ProcLibSleepHeapNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;

namespace Erlang.Tests;

internal static class ProcLibSleepHeapChecks
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    internal static async Task Run()
    {
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.Managed(Guard.ListsModule),
            RuntimeModuleSelection.Managed(Guard.ProcLib)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        runtime.Modules.Register(
            Worker,
            Wake,
            1,
            async (child, args) =>
        {
            var command = await Receive(child);
            runtime.Send(actor.Process.Pid, Tuple(A(Ready), child.Self, args[0]));
            if (command.Equals(A(Again))) return await Sleep(child, args[0]);
            Equal(A(Wake), command);

            return A(Guard.Normal);
        }
        );

        await actor.InvokeAsync(async context =>
        {
            // Live words measured in OTP 29.2.1 after the hibernate/3 full
            // sweep. The outer argument list includes module, function and
            // a singleton inner list. The reserved stack cell is separate.
            var map = new MapTerm(Enumerable.Range(1, 5).Select(i => new KeyValuePair<Term, Term>(I(i), Tuple(A(ProcLibSleepHeapNames.Field), I(i)))));
            var reference = await Bif(context, Hibernation.MakeRef);
            foreach (var (value, live, binary) in new (Term, int, int)[]
            {
                (Nil.Value, 8, 0),
                (context.Self, 8, 0),
                (reference, 11, 0),
                (new Integer(-(BigInteger.One << 130)), 12, 0),
                (new FloatTerm(3.25), 10, 0),
                (Cons.From(Enumerable.Range(1, 160).Select(i => (Term)I(i))), 328, 0),
                (map, 37, 0),
                (new BitString(new byte[3]), 11, 0),
                (new BitString(new byte[512]), 16, 64)
            })
            {
                await Cycle(
                    context,
                    value,
                    live,
                    binary,
                    false
                );
                await Cycle(
                    context,
                    value,
                    live,
                    binary,
                    true
                );
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Guard.ErlangModule,
            function,
            args
        );

    private static ValueTask<Term> Sleep(ProcessContext context, Term value)
        => context.Runtime.Modules.Call(
            context,
            Guard.ProcLib,
            Guard.Hibernate,
            A(Worker),
            A(Wake),
            List(value)
        );

    private static async Task<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(item => item, Timeout) ?? throw new TimeoutException(Failure);

    private static async Task Cycle(
        ProcessContext parent,
        Term value,
        int live,
        int binary,
        bool kill
    )
    {
        var entered = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (child, monitor) = parent.Runtime.SpawnMonitor(parent, context =>
        {
            entered.SetResult(context);

            return Sleep(context, value);
        });
        var target = await entered.Task.WaitAsync(Timeout);
        await Inspect(
            parent,
            child.Pid,
            target,
            live,
            binary
        );
        var ready = Tuple(A(Ready), child.Pid, value);
        parent.Runtime.Send(child.Pid, A(Again));
        Equal(ready, await Receive(parent));
        await Inspect(
            parent,
            child.Pid,
            target,
            live,
            binary
        );
        object heap = Property(target, HeapProperty);
        if (kill)
            await Bif(
                parent,
                ErlangExceptionClasses.Exit,
                child.Pid,
                A(Kill)
            );
        else
        {
            parent.Runtime.Send(child.Pid, A(Wake));
            Equal(ready, await Receive(parent));
        }
        Term reason = A(kill ? Killed : Guard.Normal);
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            monitor,
            A(Guard.Process),
            child.Pid,
            reason
        ), await Receive(parent));
        Equal(reason, await child.Completion.WaitAsync(Timeout));
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var snapshot = Property(heap, Snapshot);
            if ((long)Property(snapshot, Capacity) == 0 && (int)Property(snapshot, RootFrames) == 0) break;
            if (watch.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
    }

    private static async Task Inspect(
        ProcessContext parent,
        Pid child,
        ProcessContext target,
        int live,
        int binary
    )
    {
        var waiting = List(
            Tuple(A(Hibernation.Status), A(Guard.Waiting)),
            Tuple(A(Hibernation.Current), Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(3)))
        );
        var keys = List(A(Hibernation.Status), A(Hibernation.Current));
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var status = await Bif(
                parent,
                Guard.ProcessInfo,
                child,
                keys
            );
            if (status.Equals(waiting)) break;
            if (status.Equals(A(Guard.Undefined))) throw new InvalidOperationException($"{Failure} {await Receive(parent)}");
            if (watch.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }

        var info = await Bif(
            parent,
            Guard.ProcessInfo,
            child,
            List(
                A(HeapSize),
                A(Total),
                A(StackSize),
                A(Collection)
            )
        );

        object heap = Property(target, HeapProperty);

        long Completed() => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);
        long completed = Completed();
        var success = A(Collector.True);
        foreach (string kind in new[] { Collector.Major, Collector.Minor })
        {
            var type = Tuple(A(Kind), A(kind));
            Equal(success, await Bif(
                parent,
                Collector.Function,
                child,
                List(type)
            ));
            Equal(I(completed), I(Completed()));
            var request = await Bif(parent, Hibernation.MakeRef);
            Equal(A(Async), await Bif(
                parent,
                Collector.Function,
                child,
                List(type, Tuple(A(Async), request))
            ));
            Equal(Tuple(A(Collector.Function), request, success), await Receive(parent));
            Equal(I(completed), I(Completed()));
            Equal(info, await Bif(
                parent,
                Guard.ProcessInfo,
                child,
                List(
                    A(HeapSize),
                    A(Total),
                    A(StackSize),
                    A(Collection)
                )
            ));
        }

        static Term Value(Term list, string key) => Cons.Items(list).Cast<TupleTerm>().Single(pair => pair.Items[0].Equals(A(key))).Items[1];
        var collection = Value(info, Collection);
        Equal(I(1), Value(info, StackSize));
        Equal(I(1), Value(collection, StackSize));
        Equal(I(live), Value(collection, HeapSize));
        Equal(I(live), Value(collection, Recent));
        Equal(I(binary), Value(collection, Virtual));
        int capacity = live + 5;
        Equal(I(capacity), Value(collection, Block));
        Equal(I(capacity), Value(info, HeapSize));
        Equal(I(capacity), Value(info, Total));
        // The snapshot sums native slab lengths under the heap gate.
        var snapshot = Property(Property(target, HeapProperty), Snapshot);
        Equal(I(capacity), I((long)Property(snapshot, Capacity)));
        if ((int)Property(snapshot, RootFrames) == 0) throw new InvalidOperationException(Failure);
    }

    private static void Equal(Term expected, Term observed)
    {
        if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {expected} {observed}");
    }
}
