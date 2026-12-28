using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using static Erlang.Term;
using static Erlang.Tests.ProcLibHibernateLimitNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;
using QueueCase = Erlang.Tests.ProcLibQueuedHibernateNames;

namespace Erlang.Tests;

internal static partial class ProcLibHibernateLimitChecks
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static Task<ProcessRuntime> Create()
    {
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.Managed(Guard.ListsModule),
            RuntimeModuleSelection.Managed(Guard.ProcLib),
            RuntimeModuleSelection.Managed(Collector.Module)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
    }

    internal static async Task Run()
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
            runtime.Send((Pid)args[0], A(Arena.Ready));
            Equal(A(Guard.Start), await Receive(child));

            return await runtime.Modules.Call(
                child,
                ((Atom)args[1]).Name,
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

        foreach (string module in new[] { Guard.ErlangModule, Guard.ProcLib })
            foreach (int limit in new[] { 0, 233, 239, 240, 245, 246, 252, 253, 257, 258, 465, 466 })
            {
                await using var actor = new RuntimeNodeFoundationHostActor(runtime);
                try
                {
                    await actor.InvokeAsync(async parent =>
                    {
                        await Inspect(
                            parent,
                            children,
                            module,
                            limit
                        );

                        return true;
                    });
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException($"{Failure} {module} {limit}", error);
                }
            }
        Require(children.IsEmpty);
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

    private static async Task<(long Count, long Words)> Gc(ProcessContext parent)
    {
        var sample = (TupleTerm)await Bif(parent, Statistics, A(QueueCase.Collection));
        Equal(I(0), sample.Items[2]);

        return ((long)((Integer)sample.Items[0]).Value, (long)((Integer)sample.Items[1]).Value);
    }

    private static async Task Inspect(
        ProcessContext parent,
        ConcurrentQueue<ProcessContext> children,
        string module,
        int limit
    )
    {
        var max = new MapTerm([new(A(Size), I(limit)), new(A(Logger), A(False)), new(A(Arena.Kill), A(Collector.True))]);
        var options = List(A(Guard.MonitorTag), Tuple(A(Minimum), I(233)), Tuple(A(Maximum), max));
        var handle = (TupleTerm)await Bif(
            parent,
            Guard.SpawnOpt,
            A(Worker),
            A(Guard.Worker),
            List(parent.Self, A(module)),
            options
        );
        var pid = (Pid)handle.Items[0];
        var reference = handle.Items[1];
        Equal(A(Arena.Ready), await Receive(parent));
        if (!children.TryDequeue(out var child)) throw new InvalidOperationException(Failure);
        Equal(pid, child.Self);
        var heap = Property(child, Collector.Heap);
        var gate = Property(heap, Collector.HeapGate);

        long Completed() => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);

        object SlabObject() => ((IEnumerable)Field(heap, Slabs)!).Cast<object>().Single();
        object original;
        lock (gate)
        {
            original = Property(SlabObject(), Cells);
            Require((int)Property(original, Length) == 233);
        }
        long initial = Completed();
        var before = await Gc(parent);
        parent.Runtime.Send(pid, A(Guard.Start));
        var sleep = await Snapshot(parent, pid, true);
        bool wrapper = module == Guard.ProcLib;
        int compact = wrapper ? 13 : 7;
        Require(Completed() == initial + 1);
        Equal(I(compact), FieldValue(sleep, Arena.HeapSize));
        Equal(I(compact), FieldValue(sleep, Arena.Total));
        CheckLimit(sleep, limit, 0);
        lock (gate)
        {
            var slab = SlabObject();
            var buffer = Property(slab, Cells);
            Require((int)Property(buffer, Length) == compact);
            Require((int)Property(buffer, Roots) == compact - 5);
            Require((int)Property(buffer, Headers) == 0);
            Require((int)Property(buffer, Numeric) == 0);
            Require((int)Property(slab, FreeWords) == 4);
            bool same = limit > 0 && limit < 233 + compact;
            Require(ReferenceEquals(original, buffer) == same);
            Require((bool)Property(original, Disposed) != same);
        }
        var during = await Gc(parent);
        Require(before == during);

        parent.Runtime.Send(pid, A(Arena.Wake));
        bool rejected = wrapper && limit is > 0 and < 253;
        if (!rejected)
        {
            Equal(A(QueueCase.Awake), await Receive(parent));
            var awake = await Snapshot(parent, pid, false);
            int minor = wrapper ? 1 : 0;
            CheckLimit(awake, limit, minor);
            Equal(I(wrapper ? 233 : 7), FieldValue(awake, Arena.HeapSize));
            Equal(I(wrapper ? 245 : 7), FieldValue(awake, Arena.Total));
            Require(Completed() == initial + 1 + minor);
            var after = await Gc(parent);
            Require(after.Count == during.Count + minor);
            // The six words in the outer argument list are dead. The
            // protected apply still holds the original two-word [Parent].
            Require(after.Words == during.Words + (wrapper ? 6 : 0));
            parent.Runtime.Send(pid, A(Guard.Release));
        }
        var reason = A(rejected ? Arena.Killed : Guard.Normal);
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            reference,
            A(Guard.Process),
            pid,
            reason
        ), await Receive(parent));
        if (rejected)
        {
            Require(Completed() == initial + 1);
            Require(await Gc(parent) == during);
        }
        var wait = Stopwatch.StartNew();
        while ((long)Property(heap, Arena.Capacity) != 0)
        {
            if (wait.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
    }

    private static void CheckLimit(Term fields, int limit, int minor)
    {
        var gc = FieldValue(fields, QueueCase.Collection);
        var maximum = new MapTerm([
            new(A(Size), I(limit)), new(A(Logger), A(False)),
            new(A(Arena.Kill), A(Collector.True)), new(A(Shared), A(False))
        ]);
        Equal(maximum, FieldValue(gc, Maximum));
        Equal(I(minor), FieldValue(gc, QueueCase.Minor));
    }

    private static async Task<Term> Snapshot(ProcessContext parent, Pid pid, bool sleeping)
    {
        var timeout = Stopwatch.StartNew();
        while (true)
        {
            var fields = await Bif(
                parent,
                Guard.ProcessInfo,
                pid,
                List(
                    A(Hibernation.Status),
                    A(Hibernation.Current),
                    A(Arena.HeapSize),
                    A(Arena.Total),
                    A(QueueCase.Collection)
                )
            );
            if (fields.Equals(A(Guard.Undefined))) throw new InvalidOperationException($"{Failure} {await Receive(parent)}");
            if (FieldValue(fields, Hibernation.Status).Equals(A(Guard.Waiting)) && (!sleeping ||
                FieldValue(fields, Hibernation.Current).Equals(Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(3))))) return fields;
            if (timeout.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
    }

    private static Term FieldValue(Term list, string name)
        => Cons.Items(list).Cast<TupleTerm>().Single(pair => pair.Items[0].Equals(A(name))).Items[1];

    private static void Equal(Term expected, Term observed)
    {
        if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {expected} {observed}");
    }

    internal static async Task Safety()
    {
        await using var runtime = await Create();
        foreach (string control in new[] { Shift, Pin, Borrow, Header, PinnedHeader, Number })
        {
            try
            {
                await CheckRoot(runtime, control);
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"{Failure} {control}", error);
            }
        }
        runtime.AssertManagedOnly();
    }

    private static async Task CheckRoot(ProcessRuntime runtime, string control)
    {
        const BindingFlags constructors = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var heap = Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(HeapType, true)!,
            constructors,
            null,
            [runtime],
            null
        )!;
        Call(heap, Initial);
        var gate = Property(heap, Collector.HeapGate);
        object source;
        object buffer;
        lock (gate)
        {
            source = ((IEnumerable)Field(heap, Slabs)!).Cast<object>().Single();
            buffer = Property(source, Cells);
            Require((int)Property(buffer, Length) == 233);
        }
        try
        {
            using var frame = (IDisposable)Call(heap, Collector.Enter)!;
            int slot = (int)Call(frame, Collector.Reserve)!;
            int alias = (int)Call(frame, Collector.Reserve)!;
            Term list = List(I(3), I(5), I(7));
            Term expected = control switch
            {
                Header or PinnedHeader => Tuple(I(9), list),
                Number => new FloatTerm(3.5),
                _ => list
            };

            // Leave a one-word hole before a real imported graph. Each move
            // of a two-cell cons will overlap its old range by one cell.
            lock (gate) Require((int)Call(source, Collector.Reserve, 1)! == 0);
            try
            {
                Call(
                    frame,
                    Collector.Set,
                    slot,
                    expected
                );
            }
            finally
            {
                lock (gate) Call(
                    source,
                    ReleaseCell,
                    0,
                    1
                );
            }
            var held = (Term)Call(frame, Collector.Read, slot)!;
            Call(
                frame,
                Collector.Set,
                alias,
                held
            );
            var block = Call(heap, Storage, held)!;
            int start = (int)Property(block, Offset);
            Require(start > 0);
            Require(ReferenceEquals(source, Property(block, Slab)));
            nint raw = 0;
            lock (gate)
            {
                if (control == Pin) Call(block, Pin);
                if (control == PinnedHeader)
                {
                    Call(
                        heap,
                        Capture,
                        block,
                        0,
                        1
                    );
                    raw = (nint)Call(
                        heap,
                        Raw,
                        block,
                        0,
                        1
                    )!;
                    Require(raw != 0);
                }
            }

            using var loan = control == Borrow ? (IDisposable)Call(
                heap,
                Borrow,
                frame,
                held
            )! : null;
            if (loan is not null)
            {
                Call(frame, Collector.Clear, slot);
                Call(frame, Collector.Clear, alias);
            }
            Call(
                heap,
                Collect,
                true,
                ushort.MaxValue,
                0UL,
                233UL,
                (0UL, 0, true)
            );
            var saved = Call(heap, Begin, true)!;
            try
            {
                // Prove that an admitted shrink reuses the buffer owner. The
                // allocator may change its address only for this free graph.
                Require(ReferenceEquals(source, Property(block, Slab)));
                Require(ReferenceEquals(buffer, Property(source, Cells)));
                Require((int)Property(buffer, Length) == (control == Shift ? 11 : 233));
                Require((int)Property(block, Offset) == (control == Shift ? start - 1 : start));
                if (control == Shift)
                {
                    Require((int)Property(buffer, Roots) == 6);
                    Require((int)Property(source, FreeWords) == 4);
                }
                if (control is Header or PinnedHeader) Require((int)Property(buffer, Headers) != 0);
                if (control == Number) Require((int)Property(buffer, Numeric) != 0);
                if (control == PinnedHeader)
                    lock (gate) Require(raw == (nint)Call(
                        heap,
                        Raw,
                        block,
                        0,
                        1
                    )!);
                if (loan is null)
                {
                    Equal(expected, (Term)Call(frame, Collector.Read, slot)!);
                    Equal(expected, (Term)Call(frame, Collector.Read, alias)!);
                    Require(ReferenceEquals(block, Call(heap, Storage, Call(frame, Collector.Read, alias)!)));
                }
                else Equal(expected, (Term)Property(loan, Value));
            }
            finally
            {
                Call(heap, End, saved);
            }
            Equal(expected, held);
            if (loan is not null)
            {
                frame.Dispose();
                var retirement = (Task)Call(heap, Retire)!;
                Require(!retirement.IsCompleted);
                Equal(expected, (Term)Property(loan, Value));
                loan.Dispose();
                await retirement.WaitAsync(Timeout);
                Refused(() => Call(
                    heap,
                    Collector.Read,
                    block,
                    0
                ));
            }
        }
        finally
        {
            await ((Task)Call(heap, Retire)!).WaitAsync(Timeout);
        }
        Require((bool)Property(buffer, Disposed));
        Require((long)Property(heap, Arena.Capacity) == 0);
    }
}
