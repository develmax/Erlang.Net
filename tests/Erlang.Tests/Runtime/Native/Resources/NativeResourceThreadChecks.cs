using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;
using static Erlang.Tests.NativeResourceThreadAccess;

namespace Erlang.Tests;

internal static class NativeResourceThreadChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task GuestGcUsesActualNormalAuxiliaryOnce()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var provider = Provider(runtime);
        int calls = 0, kind = -1, lane = 0, thread = 0;
        bool selected = false;
        Exception? observation = null;
        Destructor callback = (_, _) =>
        {
            try
            {
                kind = ThreadType();
                lane = AuxiliaryLane();
                thread = Environment.CurrentManagedThreadId;
                selected = ActualSelectedAuxiliary(runtime, lane);
                Interlocked.Increment(ref calls);
            }
            catch (Exception error)
            {
                observation = error;
            }
        };
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(callback));
        int broker = BrokerThread(runtime);
        BitString binary = Binary(runtime, payload);
        try
        {
            await actor.Invoke(context =>
 {
     ReleaseViaGuestGc(context, payload, binary);

     return true;
 });
            await ((Task)Property(payload, NativeResourceTestNames.Retired)).WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(observation is null && calls == 1 && kind == NativeResourceTestNames.NormalThread
                && lane > 0 && selected && thread != broker);
            NativeResourceLifetimeAccess.Check(ThreadType() == NativeResourceTestNames.ForeignThread && AuxiliaryLane() == 0);
        }
        finally
        {
            await ((Task)Call(provider.Bindings, NativeResourceTestNames.RetireImage)!).WaitAsync(Deadline);
            GC.KeepAlive(callback);
        }
    }

    internal static async Task NonGcRouteIsNotSilentlyReclassified()
    {
        await HeldActualAuxiliaryAcknowledgment(false);
        await HeldActualAuxiliaryAcknowledgment(true);
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var provider = Provider(runtime);
        int kind = -1, lane = -1, calls = 0;
        Destructor callback = (_, _) =>
        {
            kind = ThreadType();
            lane = AuxiliaryLane();
            Interlocked.Increment(ref calls);
        };
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(callback));
        var root = (IDisposable)Call(payload, NativeResourceTestNames.RetainRoot)!;
        try
        {
            Call(payload, NativeResourceTestNames.ReleaseNative);
            root.Dispose();
            await ((Task)Property(payload, NativeResourceTestNames.Retired)).WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(calls == 1 && kind == NativeResourceTestNames.ForeignThread && lane == 0);
        }
        finally
        {
            root.Dispose();
            await ((Task)Call(provider.Bindings, NativeResourceTestNames.RetireImage)!).WaitAsync(Deadline);
            GC.KeepAlive(callback);
        }
    }

    internal static async Task HeldNormalDestructorKeepsImageAndClosePhysical()
    {
        var runtime = OwnedGuestRuntimeFactory.Create();
        var actor = new RuntimeNodeFoundationHostActor(runtime);
        var provider = Provider(runtime);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int kind = -1, calls = 0;
        bool released = false;
        Destructor callback = (_, _) =>
        {
            kind = ThreadType();
            entered.Set();
            released = release.Wait(Deadline);
            Interlocked.Increment(ref calls);
        };
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(callback));
        BitString binary = Binary(runtime, payload);
        Task? closing = null, retiring = null;
        try
        {
            await actor.Invoke(context =>
 {
     ReleaseViaGuestGc(context, payload, binary);

     return true;
 });
            NativeResourceLifetimeAccess.Check(entered.Wait(Deadline));
            object domain = Property(runtime, NativeResourceTestNames.ResourceDomain);
            await ((Task)Property(domain, NativeResourceTestNames.AuxReady)).WaitAsync(Deadline);
            object accounting = Property(Property(runtime, NativeResourceTestNames.Statistics), NativeResourceTestNames.Microstates);
            object action = Enum.Parse(
                typeof(ProcessRuntime).Assembly.GetType(NativeResourceTestNames.MicrostateActionType, true)!,
                NativeResourceTestNames.Gather
            );
            object request = Call(
                accounting,
                NativeResourceTestNames.CreateMicrostateRequest,
                action,
                0
            )!;
            object control = Call(domain, NativeResourceTestNames.PrepareAuxiliary, request)!;
            Call(control, NativeResourceTestNames.PublishAuxiliary);
            await ((Task)Property(control, NativeResourceTestNames.AuxCompletion)).WaitAsync(Deadline);
            var row = (MapTerm)Cons.Items((Term)Call(request, NativeResourceTestNames.MicrostateResult)!).Single();
            NativeResourceLifetimeAccess.Check(row.Entries.Any(pair =>
                pair.Key is Atom { Name: NativeResourceTestNames.MicrostateType }
                && pair.Value is Atom { Name: NativeResourceTestNames.AuxiliaryType }));
            NativeResourceLifetimeAccess.Check(!release.IsSet && calls == 0);
            retiring = (Task)Call(provider.Bindings, NativeResourceTestNames.RetireImage)!;
            NativeResourceLifetimeAccess.Check(!retiring.IsCompleted && !provider.Owner.Disposed);
            closing = runtime.DisposeAsync().AsTask();
            NativeResourceLifetimeAccess.Check(!closing.IsCompleted && !provider.Owner.Disposed);
        }
        finally
        {
            release.Set();
            await ((Task)Property(payload, NativeResourceTestNames.Retired)).WaitAsync(Deadline);
            if (retiring is not null) await retiring.WaitAsync(Deadline);
            if (closing is not null) await closing.WaitAsync(Deadline);
            await runtime.DisposeAsync();
            try
            {
                await actor.DisposeAsync();
            }
            catch (OperationCanceledException) { }
            GC.KeepAlive(callback);
        }
        NativeResourceLifetimeAccess.Check(released && calls == 1 && kind == NativeResourceTestNames.NormalThread && provider.Owner.Disposed);
    }

    private static async Task HeldActualAuxiliaryAcknowledgment(bool closeVm)
    {
        // Reserve failure storage before acquiring any fixture ownership.
        var cleanupFailures = new Exception?[NativeResourceTestNames.CleanupFailureCapacity];
        int cleanupCount = 0;
        Exception? primary = null;
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null, killer = null;
        object? payload = null, bindings = null;
        IDisposable? root = null;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int calls = 0, kind = -1, lane = -1;
        bool released = false, nativeReleased = false;
        Destructor callback = (_, _) =>
        {
            kind = ThreadType();
            lane = AuxiliaryLane();
            entered.Set();
            released = release.Wait(Deadline);
            Interlocked.Increment(ref calls);
        };
        Task? closing = null, retiring = null;
        Task<Term>? invocation = null;
        try
        {
            runtime = OwnedGuestRuntimeFactory.Create();
            actor = new RuntimeNodeFoundationHostActor(runtime);
            killer = new RuntimeNodeFoundationHostActor(runtime);
            var provider = Provider(runtime);
            bindings = provider.Bindings;
            payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(callback));
            root = (IDisposable)Call(payload, NativeResourceTestNames.RetainRoot)!;
            ProcessContext context = await actor.Ready;
            await killer.Ready;
            object domain = Property(runtime, NativeResourceTestNames.ResourceDomain);
            await ((Task)Property(domain, NativeResourceTestNames.AuxReady)).WaitAsync(Deadline);
            // Native release plus its final real resource root selects the
            // existing non-GC route, executing this destructor on actual Aux.
            Call(payload, NativeResourceTestNames.ReleaseNative);
            nativeReleased = true;
            root.Dispose();
            NativeResourceLifetimeAccess.Check(entered.Wait(Deadline));
            invocation = actor.InvokeAsync(async caller => await runtime.Modules.Call(
                caller,
                NativeResourceTestNames.ErlangModule,
                NativeResourceTestNames.SystemFlag,
                Term.A(NativeResourceTestNames.MicrostateFlag),
                Term.A(NativeResourceTestNames.True)
            ));
            object? ticket = null;
            await StatisticsTrapTestAccess.WaitUntil(() =>
            {
                ticket = QueuedActualAuxiliary(domain);

                return ticket is not null;
            });
            Task acknowledged = (Task)Property(ticket!, NativeResourceTestNames.AuxCompletion);
            NativeResourceLifetimeAccess.Check(!acknowledged.IsCompleted && !invocation.IsCompleted
                && !actor.Process.Completion.IsCompleted && calls == 0);
            retiring = (Task)Call(provider.Bindings, NativeResourceTestNames.RetireImage)!;
            NativeResourceLifetimeAccess.Check(!retiring.IsCompleted && !provider.Owner.Disposed);
            if (closeVm)
                closing = runtime.DisposeAsync().AsTask();
            else
                await killer.InvokeAsync(caller =>
                {
                    runtime.Exit(caller, actor.Process.Pid, Term.A(NativeResourceTestNames.Kill));

                    return Task.FromResult<Term>(Nil.Value);
                });
            await StatisticsTrapTestAccess.WaitUntil(() => context.Cancellation.IsCancellationRequested);
            // Cancellation cannot manufacture the ACK, retire the request, or
            // complete VM/process teardown while its actual callback is held.
            NativeResourceLifetimeAccess.Check(!acknowledged.IsCompleted && !invocation.IsCompleted
                && !actor.Process.Completion.IsCompleted && !retiring.IsCompleted
                && (closing is null || !closing.IsCompleted) && calls == 0);
            release.Set();
            await acknowledged.WaitAsync(Deadline);
            await StatisticsTrapTestAccess.Failed(invocation);
            await actor.Process.Completion.WaitAsync(Deadline);
            await ((Task)Property(payload, NativeResourceTestNames.Retired)).WaitAsync(Deadline);
            await retiring.WaitAsync(Deadline);
            closing ??= runtime.DisposeAsync().AsTask();
            await closing.WaitAsync(Deadline);
            object snapshot = Call(domain, NativeResourceTestNames.DomainSnapshot)!;
            object heap = Property(context, NativeResourceTestNames.Heap);
            object heapSnapshot = Property(heap, NativeResourceTestNames.HeapSnapshot);
            NativeResourceLifetimeAccess.Check(acknowledged.IsCompletedSuccessfully
                && released && calls == 1 && kind == NativeResourceTestNames.ForeignThread && lane == 0
                && provider.Owner.Disposed && QueuedActualAuxiliary(domain) is null
                && (long)Property(snapshot, NativeResourceTestNames.LiveNativeBytes) == 0
                && (int)Property(snapshot, NativeResourceTestNames.LiveResources) == 0
                && (int)Property(snapshot, NativeResourceTestNames.Pending) == 0
                && (bool)Property(snapshot, NativeResourceTestNames.WorkerJoined)
                && (bool)Property(snapshot, NativeResourceTestNames.CompletedSuccessfully)
                && (int)Property(heapSnapshot, NativeResourceTestNames.RootFrames) == 0
                && (long)Property(heapSnapshot, NativeResourceTestNames.LivePayloadWords) == 0
                && (int)Property(heapSnapshot, NativeResourceTestNames.Blocks) == 0
                && (int)runtime.Modules.GetType().GetField(NativeResourceTestNames.TrapUses, Instance)!.GetValue(runtime.Modules)! == 0);
        }
        catch (Exception error)
        {
            primary = error;
        }
        finally
        {
            // Every actual owner gets an independent cleanup attempt. Captures
            // cannot allocate and prevent a later owner from being released.
            try
            {
                release.Set();
            }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                if (payload is not null && !nativeReleased)
                    Call(payload, NativeResourceTestNames.ReleaseNative);
            }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                root?.Dispose();
            }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                if (payload is not null)
                    await ((Task)Property(payload, NativeResourceTestNames.Retired)).WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                if (bindings is not null)
                {
                    retiring ??= (Task)Call(bindings, NativeResourceTestNames.RetireImage)!;
                    await retiring.WaitAsync(Deadline);
                }
            }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                if (runtime is not null) await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            try
            {
                if (killer is not null) await killer.DisposeAsync();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                cleanupFailures[cleanupCount++] = error;
            }
            GC.KeepAlive(callback);
        }
        if (cleanupCount != 0)
        {
            var failures = new List<Exception>();
            if (primary is not null) failures.Add(primary);
            for (int index = 0; index < cleanupCount; index++)
                failures.Add(cleanupFailures[index]!);
            throw new AggregateException(failures);
        }
        if (primary is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(primary).Throw();
    }

    private static object? QueuedActualAuxiliary(object domain)
    {
        // Observe the actual inbox without mutating ticket state, synthesizing
        // replies, or invoking the callback outside its owning worker.
        object domainGate = domain.GetType().GetField(NativeResourceTestNames.DomainGate, Instance)!.GetValue(domain)!;
        lock (domainGate)
        {
            var queued = (System.Collections.IEnumerable)domain.GetType().GetField(NativeResourceTestNames.AuxiliaryQueue, Instance)!.GetValue(domain)!;

            return queued.Cast<object>().SingleOrDefault();
        }
    }
}
