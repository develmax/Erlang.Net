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
    internal static async Task ReadonlyBinary()
    {
        await using var runtime = await Create();
        var children = new ConcurrentQueue<ProcessContext>();
        var bytes = new BitString(Enumerable.Range(0, 512).Select(i => (byte)i).ToArray());
        runtime.Modules.Register(
            Worker,
            Guard.Worker,
            3,
            async (child, args) =>
        {
            Equal(A(Guard.Undefined), await Bif(
                child,
                Guard.Put,
                I(0),
                args[2]
            ));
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
            Equal(bytes, child.Dictionary[I(0)]);
            runtime.Send((Pid)args[0], A(QueueCase.Awake));
            Equal(A(Arena.Wake), await Receive(child));
            var signal = await Receive(child);
            if (signal.Equals(A(Guard.Declined))) return await Bif(child, Exit, signal);
            Equal(A(Guard.Release), signal);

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
        foreach (bool shared in new[] { false, true })
            foreach (bool kill in new[] { false, true })
                foreach (int size in new[] { 232, 233, 234, 302, 303, 304, 366, 367, 368 })
                {
                    try
                    {
                        await actor.InvokeAsync(parent => VerifyBinary(
                            parent,
                            children,
                            bytes,
                            shared,
                            kill,
                            size
                        ));
                    }
                    catch (Exception error)
                    {
                        throw new InvalidOperationException($"{Failure} {size} {kill} {shared}", error);
                    }
                }
        // Direct erlang:hibernate has no apply allocation before the wake
        // callback. Throw from that callback with the compact chain intact.
        await actor.InvokeAsync(parent => VerifyBinary(
            parent,
            children,
            bytes,
            true,
            true,
            233,
            crash: true
        ));
        Require(children.IsEmpty);
        runtime.AssertManagedOnly();
    }

    private static async Task<bool> VerifyBinary(
        ProcessContext parent,
        ConcurrentQueue<ProcessContext> children,
        BitString bytes,
        bool shared,
        bool kill,
        int limit,
        bool crash = false
    )
    {
        Term Flag(bool enabled) => A(enabled ? Collector.True : False);
        var maximum = new MapTerm([new(A(Size), I(limit)), new(A(Arena.Kill), Flag(kill)),
            new(A(Logger), Flag(true)), new(A(Shared), Flag(shared))]);
        var options = List(
            A(Guard.MonitorTag),
            Tuple(A(Minimum), I(233)),
            Tuple(A(Threshold), I(24)),
            Tuple(A(Maximum), maximum)
        );
        TupleTerm handle;
        try
        {
            handle = (TupleTerm)await Bif(
                parent,
                Guard.SpawnOpt,
                A(Worker),
                A(Guard.Worker),
                List(parent.Self, A(crash ? Guard.ErlangModule : Guard.ProcLib), bytes),
                options
            );
        }
        catch (ErlangException error) when (limit == 232)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Equal(A(ErlangErrorReasons.BadArgument), error.Reason);

            return true;
        }
        Require(limit >= 233);
        var pid = (Pid)handle.Items[0];
        Equal(A(Arena.Ready), await Receive(parent));
        if (!children.TryDequeue(out var child)) throw new InvalidOperationException(Failure);
        Equal(pid, child.Self);
        object heap = Property(child, Collector.Heap);
        object gate = Property(heap, Collector.HeapGate);

        long Completed() => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);
        long initial = Completed();
        var before = await Gc(parent);
        parent.Runtime.Send(pid, A(Guard.Start));
        var sleep = await Snapshot(parent, pid, true);
        Equal(I(crash ? 18 : 24), FieldValue(sleep, Arena.HeapSize));
        Equal(I(crash ? 18 : 24), FieldValue(sleep, Arena.Total));
        Equal(maximum, FieldValue(FieldValue(sleep, QueueCase.Collection), Maximum));
        Task retirement;
        object compact;
        lock (gate)
        {
            var node = ((IDictionary)Field(heap, Offheap)!).Values.Cast<object>().Single();
            retirement = (Task)Property(Property(node, BinaryMoveNames.Backing), BinaryMoveNames.Retirement);
            compact = ((IEnumerable)Field(heap, Slabs)!).Cast<object>().Single();
            var buffer = Property(compact, Cells);
            Require((int)Property(buffer, Length) == (crash ? 18 : 24));
            Require((int)Property(buffer, Headers) == 3 && (int)Property(buffer, Numeric) == 6);
            Require((int)Property(buffer, Roots) == (crash ? 4 : 10));
            Require((int)Property(compact, FreeWords) == 4);
        }
        Require(!retirement.IsCompleted && Completed() == initial + 1);
        Require(await Gc(parent) == before);
        parent.Runtime.Send(pid, A(Arena.Wake));
        int peak = 303 + (shared ? 512 / IntPtr.Size : 0);
        bool rejected = !crash && kill && limit < peak;
        if (!crash && limit < peak)
        {
            var notice = await Receive(parent);
            if (notice is not TupleTerm { Items: [Atom { Name: Log }, Atom { Name: Error }, _, var args, MapTerm] })
                throw new InvalidOperationException($"{Failure} {notice}");
            var message = Cons.Items(args).ToArray();
            Require(message.Length == 8);
            Equal(pid, message[0]);
            Equal(I(limit), message[1]);
            // Only the threshold includes shared binary overhead.
            Equal(I(303), message[2]);
            Equal(Flag(kill), message[3]);
            Equal(Flag(true), message[4]);
            Equal(I(1), message[5]);
            Equal(I(257), FieldValue(message[6], Arena.Block));
            Equal(I(51), FieldValue(message[6], OldHeapBlock));
        }
        bool interrupt = !kill && limit == 233;
        if (!rejected)
        {
            Equal(A(QueueCase.Awake), await Receive(parent));
            var awake = await Snapshot(parent, pid, false);
            Equal(I(crash ? 18 : 233), FieldValue(awake, Arena.HeapSize));
            Equal(I(crash ? 18 : 284), FieldValue(awake, Arena.Total));
            Require(!retirement.IsCompleted && Completed() == initial + (crash ? 1 : 2));
            if (!crash)
                lock (gate)
                {
                    var old = Field(heap, Promotion)!;
                    var buffer = Property(old, Cells);
                    Require((int)Property(buffer, Length) == 51 && (int)Property(old, FreeWords) == 38);
                    Require((int)Property(buffer, Headers) == 3 && (int)Property(buffer, Numeric) == 6);
                    Require((int)Property(buffer, Roots) == 4 && !(bool)Property(buffer, Disposed));
                }
            var after = await Gc(parent);
            Require(after.Count == before.Count + (crash ? 0 : 1) && after.Words == before.Words + (crash ? 0 : 6));
            if (interrupt) Equal(Flag(true), await Bif(
                parent,
                Exit,
                pid,
                A(Arena.Kill)
            ));
            else parent.Runtime.Send(pid, A(crash ? Guard.Declined : Guard.Release));
        }
        string reason = rejected || interrupt ? Arena.Killed : crash ? Guard.Declined : Guard.Normal;
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            handle.Items[1],
            A(Guard.Process),
            pid,
            A(reason)
        ), await Receive(parent));
        if (rejected)
        {
            Require(Completed() == initial + 1);
            Require(await Gc(parent) == before);
        }
        await retirement.WaitAsync(Timeout);
        var wait = Stopwatch.StartNew();
        while ((long)Property(heap, Arena.Capacity) != 0)
        {
            if (wait.Elapsed > Timeout) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
        Require((bool)Property(Property(compact, Cells), Disposed));

        return true;
    }
}
