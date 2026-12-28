using System.Collections;
using System.Diagnostics;
using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.HibernateFramesNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;
using Instruction = Erlang.Tests.InPlaceHibernateNames;

namespace Erlang.Tests;

internal static partial class HibernateFramesChecks
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private static byte[] Resource(string suffix, string digest)
    {
        var assembly = typeof(HibernateFramesChecks).Assembly;
        string path = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(path)!;
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != digest)
            throw new InvalidOperationException(Failure);

        return bytes;
    }

    private static Task<ProcessRuntime> Create()
    {
        _ = Resource(Source, SourceDigest);
        string[] managed = [Guard.ErlangModule, Guard.ListsModule, Collector.Module];
        var modules = managed.Select(name => RuntimeModuleSelection.Managed(name)).ToList();
        modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(Module, Resource(Image, ImageDigest), managed));
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules), options, CancellationToken.None);
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Guard.ErlangModule,
            function,
            args
        );

    private static async Task<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(item => item, Deadline) ?? throw new TimeoutException(Failure);

    private static ProcessContext Child(ProcessRuntime runtime, Pid pid)
    {
        lock (Field(runtime, Budget.RuntimeGate)!)
            return (ProcessContext)((IDictionary)Field(runtime, Budget.Processes)!)[pid]!;
    }

    private static object[] LiveFrames(object heap)
        => ((IEnumerable)Field(heap, Frames)!).Cast<object>().ToArray();

    private static object Buffer(object heap)
    {
        var slab = ((IEnumerable)Field(heap, Budget.Slabs)!).Cast<object>().Single(item => !(bool)Property(item, Metadata));

        return Property(slab, Budget.Cells);
    }

    private static void Equal(Term expected, Term observed)
    {
        if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {expected} {observed}");
    }

    private static Term Item(Term list, string name)
        => Cons.Items(list).Cast<TupleTerm>().Single(pair => pair.Items[0].Equals(A(name))).Items[1];

    private static async Task Until(Func<bool> ready)
    {
        var wait = Stopwatch.StartNew();
        while (!ready())
        {
            if (wait.Elapsed > Deadline) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
    }

    // OTP 29.2.1 x64, deterministic image. Only the local reference and
    // optional 1024 cons cells remain live at the suspended instruction.
    internal static async Task Run()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var (shape, stack) in new[] {
            (Minimal, 5), (Tail, 6), (Last, 6), (Dynamic, 6), (Held, 5),
            (Deep, 517), (Data, 8), (Both, 520), (Raised, 6)
        })
            await actor.InvokeAsync(parent => Inspect(
                parent,
                shape,
                stack,
                false,
                false
            ));
    }

    internal static async Task Loans()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (bool kill in new[] { false, true })
            await actor.InvokeAsync(parent => Inspect(
                parent,
                Held,
                5,
                true,
                kill
            ));
    }

    private static async Task<bool> Inspect(
        ProcessContext parent,
        string shape,
        int stack,
        bool pinned,
        bool kill
    )
    {
        var runtime = parent.Runtime;
        var handle = (TupleTerm)(shape == Raised
            ? await runtime.Modules.Call(parent, Module, RaiseStart)
            : await runtime.Modules.Call(
                parent,
                Module,
                Guard.Start,
                A(shape)
            ));
        var pid = (Pid)handle.Items[0];
        Equal(A(shape == Held ? Hold : Arena.Ready), await Receive(parent));
        var child = Child(runtime, pid);
        var heap = Property(child, Collector.Heap);
        var gate = Property(heap, Collector.HeapGate);
        object? original = null;
        IDisposable? caller = null;
        IDisposable? callee = null;
        try
        {
            if (shape == Held)
            {
                await Until(() => (bool)Field(child, Instruction.Waiting)!);
                // Both frames own the same reference. Hold independent loans
                // across the collection or release both before the live cut.
                (object Frame, Term Value)[] roots;
                lock (gate)
                {
                    roots = LiveFrames(heap).SelectMany(frame =>
                        ((IEnumerable)Property(frame, CollectionRoots)).OfType<ReferenceTerm>()
                            .Select(value => (frame, (Term)value))).ToArray();
                    original = Buffer(heap);
                }
                Require(roots.Length == 2 && ReferenceEquals(roots[0].Value, roots[1].Value));
                caller = (IDisposable)Call(
                    heap,
                    Budget.Borrow,
                    roots[0].Frame,
                    roots[0].Value
                )!;
                callee = (IDisposable)Call(
                    heap,
                    Budget.Borrow,
                    roots[1].Frame,
                    roots[1].Value
                )!;
                if (!pinned)
                {
                    caller.Dispose();
                    callee.Dispose();
                }
                runtime.Send(pid, A(Guard.Start));
            }
            await Until(() => (bool)Field(child, Instruction.Instruction)! && (bool)Field(child, Instruction.Waiting)!);
            int live = shape is Data or Both ? 2051 : 3;
            int size = pinned ? 233 : 4 + stack + live;
            Term current = shape switch
            {
                Tail => Tuple(A(Module), A(Tail), I(0)),
                Last => Tuple(A(Module), A(Direct), I(2)),
                Dynamic => Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(0)),
                Raised => Tuple(A(Module), A(Throwing), I(2)),
                _ => Tuple(A(Module), A(Inner), I(3))
            };
            var keys = List(
                A(Hibernation.Status),
                A(Hibernation.Current),
                A(Arena.StackSize),
                A(Arena.HeapSize),
                A(Arena.Total),
                A(Arena.Collection)
            );
            var before = await Bif(
                parent,
                Guard.ProcessInfo,
                pid,
                keys
            );
            Equal(A(Guard.Waiting), Item(before, Hibernation.Status));
            Equal(current, Item(before, Hibernation.Current));
            Equal(I(stack), Item(before, Arena.StackSize));
            Equal(I(size), Item(before, Arena.HeapSize));
            Equal(I(size), Item(before, Arena.Total));
            var gc = Item(before, Arena.Collection);
            Equal(I(stack), Item(gc, Arena.StackSize));
            Equal(I(size), Item(gc, Arena.Block));
            Equal(I(live), Item(gc, Arena.HeapSize));
            object target;

            long Completed() => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);
            long collections = Completed();
            Require(collections > 0);
            lock (gate)
            {
                target = Buffer(heap);
                Equal(I(size), I((int)Property(target, Budget.Length)));
                Equal(I(pinned ? 2 : 0), I(LiveFrames(heap).Count(frame => Property(frame, Borrowed) is not null)));
                if (original is not null)
                {
                    Require(ReferenceEquals(original, target) == pinned);
                    Require((bool)Property(original, Budget.Disposed) != pinned);
                }
            }
            caller?.Dispose();
            Equal(A(Collector.True), await Bif(parent, Collector.Function, pid));
            Equal(I(collections), I(Completed()));
            Equal(before, await Bif(
                parent,
                Guard.ProcessInfo,
                pid,
                keys
            ));
            lock (gate)
            {
                Require(ReferenceEquals(target, Buffer(heap)));
                Equal(I(pinned ? 1 : 0), I(LiveFrames(heap).Count(frame => Property(frame, Borrowed) is not null)));
            }
            if (kill)
                Equal(A(Collector.True), await Bif(
                    parent,
                    Budget.Exit,
                    pid,
                    A(Arena.Kill)
                ));
            callee?.Dispose();
            if (!kill)
            {
                runtime.Send(pid, A(Arena.Wake));
                Equal(A(Done), await Receive(parent));
            }
            Equal(
                Tuple(
                    A(ProcLibStartupWaitHostNames.Down),
                    handle.Items[1],
                    A(Guard.Process),
                    pid,
                    A(kill ? Arena.Killed : Guard.Normal)
                ),
                await Receive(parent)
            );
            await Until(() => (long)Property(heap, Arena.Capacity) == 0);
            Require((bool)Property(target, Budget.Disposed));

            return true;
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"{Failure} {shape} {pinned} {kill}", error);
        }
        finally
        {
            caller?.Dispose();
            callee?.Dispose();
        }
    }
}
