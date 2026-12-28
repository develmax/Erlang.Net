using System.Diagnostics;
using static Erlang.Term;
using static Erlang.Tests.ProcLibQueuedHibernateNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;

namespace Erlang.Tests;

internal static class ProcLibQueuedHibernateChecks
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
            Arena.Wake,
            1,
            async (child, args) =>
        {
            Equal(actor.Process.Pid, args[0]);
            runtime.Send(actor.Process.Pid, A(Awake));
            var release = await child.ReceiveAsync<Term>(v => v.Equals(A(Guard.Release)) ? v : null, Timeout);
            if (release is null) throw new TimeoutException(Failure);
            Equal(A(Arena.Wake), await Receive(child));
            Equal(A(Sentinel), await Receive(child));
            Equal(Tuple(child.Self, I(3)), await Bif(child, Get, I(0)));

            return A(Guard.Normal);
        }
        );

        await actor.InvokeAsync(async parent =>
        {
            foreach (string module in new[] { Guard.ProcLib, Guard.ErlangModule })
            {
                await Inspect(parent, module, true);
                await Inspect(parent, module, false);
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

    private static async Task<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(v => v, Timeout) ?? throw new TimeoutException(Failure);

    private static async Task Inspect(ProcessContext parent, string module, bool queued)
    {
        var entered = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = parent.Runtime;
        var (child, monitor) = runtime.SpawnMonitor(
            parent,
            async c =>
        {
            entered.SetResult(c);
            Equal(A(Guard.Undefined), await Bif(
                c,
                Guard.Put,
                I(0),
                Tuple(c.Self, I(3))
            ));
            Equal(A(Collector.True), await Bif(c, Collector.Function));
            for (int i = 0; i < 3; i++)
                Equal(A(Collector.True), await Bif(
                    c,
                    Collector.Function,
                    c.Self,
                    List(Tuple(A(Arena.Kind), A(Collector.Minor)))
                ));
            runtime.Send(parent.Self, A(Arena.Ready));
            Equal(A(Guard.Start), await Receive(c));
            if (queued)
            {
                runtime.Send(c.Self, A(Arena.Wake));
                runtime.Send(c.Self, A(Sentinel));
            }

            return await runtime.Modules.Call(
                c,
                module,
                Guard.Hibernate,
                A(Worker),
                A(Arena.Wake),
                List(parent.Self)
            );
        }
        );
        var target = await entered.Task.WaitAsync(Timeout);
        Equal(A(Arena.Ready), await Receive(parent));
        var heap = Property(target, Collector.Heap);

        long Completed() => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);
        var initial = await Snapshot(parent, child.Pid, false);
        Equal(I(3), Value(Value(initial, Collection), Minor));
        Equal(I(233), Value(initial, Arena.HeapSize));
        Equal(I(245), Value(initial, Arena.Total));
        Equal(Nil.Value, Value(initial, Messages));
        long before = Completed();
        runtime.Send(child.Pid, A(Guard.Start));
        if (!queued)
        {
            var sleeping = await Snapshot(parent, child.Pid, true);
            int words = module == Guard.ProcLib ? 19 : 13;
            Equal(I(words), Value(sleeping, Arena.HeapSize));
            Equal(I(words), Value(sleeping, Arena.Total));
            Equal(Value(initial, Collection), Value(sleeping, Collection));
            Equal(Nil.Value, Value(sleeping, Messages));
            Equal(I(before + 1), I(Completed()));
            runtime.Send(child.Pid, A(Arena.Wake));
            runtime.Send(child.Pid, A(Sentinel));
        }
        Equal(A(Awake), await Receive(parent));
        var resumed = await Snapshot(parent, child.Pid, false);
        Equal(List(A(Arena.Wake), A(Sentinel)), Value(resumed, Messages));
        if (queued)
        {
            Equal(Value(initial, Collection), Value(resumed, Collection));
            Equal(Value(initial, Arena.HeapSize), Value(resumed, Arena.HeapSize));
            Equal(Value(initial, Arena.Total), Value(resumed, Arena.Total));
            Equal(I(before), I(Completed()));
        }
        else if (module == Guard.ProcLib)
        {
            // The protected apply allocates two Y registers and promotes
            // the retained dictionary through the normal minor collector.
            Equal(I(4), Value(Value(resumed, Collection), Minor));
            Equal(I(233), Value(resumed, Arena.HeapSize));
            Equal(I(284), Value(resumed, Arena.Total));
            Equal(I(before + 2), I(Completed()));
        }
        else
        {
            Equal(I(3), Value(Value(resumed, Collection), Minor));
            Equal(I(13), Value(resumed, Arena.HeapSize));
            Equal(I(13), Value(resumed, Arena.Total));
            Equal(I(before + 1), I(Completed()));
        }
        runtime.Send(child.Pid, A(Guard.Release));
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            monitor,
            A(Guard.Process),
            child.Pid,
            A(Guard.Normal)
        ), await Receive(parent));
        Equal(A(Guard.Normal), await child.Completion.WaitAsync(Timeout));
    }

    private static async Task<Term> Snapshot(ProcessContext parent, Pid pid, bool sleeping)
    {
        var wait = Stopwatch.StartNew();
        while (true)
        {
            var info = await Bif(
                parent,
                Guard.ProcessInfo,
                pid,
                List(
                    A(Hibernation.Status),
                    A(Hibernation.Current),
                    A(Collection),
                    A(Arena.HeapSize),
                    A(Arena.Total),
                    A(Messages)
                )
            );
            if (info.Equals(A(Guard.Undefined))) throw new InvalidOperationException($"{Failure} {await Receive(parent)}");
            if (Value(info, Hibernation.Status).Equals(A(Guard.Waiting)) && (!sleeping ||
                Value(info, Hibernation.Current).Equals(Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(3))))) return info;
            if (wait.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
    }

    private static Term Value(Term list, string key)
        => Cons.Items(list).Cast<TupleTerm>().Single(pair => pair.Items[0].Equals(A(key))).Items[1];

    private static void Equal(Term expected, Term observed)
    {
        if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {expected} {observed}");
    }
}
