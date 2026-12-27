using System.Collections;
using System.Diagnostics;
using static Erlang.Term;
using static Erlang.Tests.InPlaceHibernateNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;

namespace Erlang.Tests;

internal static class InPlaceHibernateChecks
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static Task<ProcessRuntime> Create()
    {
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.Managed(Collector.Module)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Guard.ErlangModule,
            function,
            args
        );

    private static void Equal(Term expected, Term actual)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{Failure} {expected} {actual}");
    }

    private static async Task<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(value => value, Timeout) ?? throw new TimeoutException(Failure);

    private static long Completed(object heap)
        => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);

    private static object Slab(object heap)
        => ((IEnumerable)Field(heap, Budget.Slabs)!).Cast<object>().Single();

    internal static async Task Queued()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var heap = Property(context, Collector.Heap);
            Call(heap, Budget.Initial);
            runtime.Send(context.Self, A(Arena.Wake));
            runtime.Send(context.Self, A(Guard.Release));
            var gate = Property(heap, Collector.HeapGate);
            object buffer;
            lock (gate) buffer = Property(Slab(heap), Budget.Cells);
            long before = Completed(heap);
            Equal(A(Ok), await Bif(context, Guard.Hibernate));
            Equal(I(before), I(Completed(heap)));
            lock (gate) Require(ReferenceEquals(buffer, Property(Slab(heap), Budget.Cells)));
            Equal(A(Arena.Wake), await Receive(context));
            Equal(A(Guard.Release), await Receive(context));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    internal static async Task Run()
    {
        foreach (int words in new[] { 0, 6 })
            foreach (int count in new[] { 0, 12 })
                foreach (bool kill in new[] { false, true })
                {
                    try
                    {
                        await Check(words, count, kill);
                    }
                    catch (Exception error)
                    {
                        throw new InvalidOperationException($"{Failure} {words} {count} {kill}", error);
                    }
                }
    }

    private static async Task Check(int words, int count, bool kill)
    {
        await using var runtime = await Create();
        await using var parent = new RuntimeNodeFoundationHostActor(runtime);
        var ready = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);

        Term Values() => List(Enumerable.Range(1, count).Select(value => (Term)I(value)).ToArray());

        runtime.Modules.Register(
            Worker,
            Guard.Worker,
            0,
            async (child, _) =>
        {
            // Saved continuation plus the caller's declared managed locals.
            using var frame = words == 0 ? null : (IDisposable)Call(child, EnterManaged, words - 1)!;
            if (count != 0)
                Equal(A(Guard.Undefined), await Bif(
                    child,
                    Guard.Put,
                    I(0),
                    Values()
                ));
            Call(Property(child, Collector.Heap), Budget.Initial);
            ready.SetResult(child);
            Equal(A(Guard.Start), await Receive(child));
            Equal(A(Ok), await Bif(child, Guard.Hibernate));
            Equal(A(Arena.Wake), await Receive(child));
            if (count != 0)
                Equal(Values(), await Bif(child, Get, I(0)));

            return A(Ok);
        }
        );
        await parent.InvokeAsync(async caller =>
        {
            var handle = (TupleTerm)await Bif(
                caller,
                Hibernation.SpawnMonitor,
                A(Worker),
                A(Guard.Worker),
                Nil.Value
            );
            var pid = (Pid)handle.Items[0];
            var child = await ready.Task.WaitAsync(Timeout);
            Equal(pid, child.Self);
            var heap = Property(child, Collector.Heap);
            var gate = Property(heap, Collector.HeapGate);
            object source;
            lock (gate) source = Property(Slab(heap), Budget.Cells);
            long initial = Completed(heap);
            runtime.Send(pid, A(Guard.Start));
            var timeout = Stopwatch.StartNew();
            while (!(bool)Field(child, Instruction)! || !(bool)Field(child, Waiting)!)
            {
                if (timeout.Elapsed > Timeout) throw new TimeoutException(Failure);
                await Task.Delay(1);
            }
            int live = count == 0 ? 0 : count * 2 + 3;
            int compact = 5 + words + live;
            var fields = await Bif(
                caller,
                Guard.ProcessInfo,
                pid,
                List(
                    A(Hibernation.Status),
                    A(Hibernation.Current),
                    A(Arena.StackSize),
                    A(Arena.HeapSize),
                    A(Arena.Total)
                )
            );
            Equal(
                List(
                    Tuple(A(Hibernation.Status), A(Guard.Waiting)),
                    Tuple(A(Hibernation.Current), Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(0))),
                    Tuple(A(Arena.StackSize), I(words + 1)),
                    Tuple(A(Arena.HeapSize), I(compact)),
                    Tuple(A(Arena.Total), I(compact))
                ),
                fields
            );
            Equal(I(initial + 1), I(Completed(heap)));
            object target;
            lock (gate)
            {
                var slab = Slab(heap);
                target = Property(slab, Budget.Cells);
                Require(!ReferenceEquals(target, source) && (bool)Property(source, Budget.Disposed));
                Equal(I(compact), I((int)Property(target, Budget.Length)));
                Equal(I(words + 4), I((int)Property(slab, Budget.FreeWords)));
                int headers = count == 0 ? 0 : 1;
                Equal(I(headers), I((int)Property(target, Budget.Headers)));
                Equal(I(live - headers), I((int)Property(target, Budget.Roots)));
            }
            Equal(A(Collector.True), await Bif(caller, Collector.Function, pid));
            Equal(I(initial + 1), I(Completed(heap)));
            lock (gate) Require(ReferenceEquals(target, Property(Slab(heap), Budget.Cells)));
            if (kill)
                Equal(A(Collector.True), await Bif(
                    caller,
                    Budget.Exit,
                    pid,
                    A(Arena.Kill)
                ));
            else
                runtime.Send(pid, A(Arena.Wake));
            Equal(
                Tuple(
                    A(ProcLibStartupWaitHostNames.Down),
                    handle.Items[1],
                    A(Guard.Process),
                    pid,
                    A(kill ? Arena.Killed : Guard.Normal)
                ),
                await Receive(caller)
            );
            timeout.Restart();
            while ((long)Property(heap, Arena.Capacity) != 0)
            {
                if (timeout.Elapsed > Timeout) throw new TimeoutException(Failure);
                await Task.Delay(1);
            }
            Require((bool)Property(target, Budget.Disposed));

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
