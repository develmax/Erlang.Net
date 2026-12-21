namespace Erlang.Tests;

internal static class NormalBarrierChecks
{
    internal static async Task ActualTurnsAuxiliaryAndDirty()
    {
        await using var runtime = new ProcessRuntime(4);
        await runtime.InitializeModulesAsync(_ => { });
        await using var normal = new RuntimeNodeFoundationHostActor(runtime);
        await using var dirty = new RuntimeNodeFoundationHostActor(runtime);
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        await using var probe = new RuntimeNodeFoundationHostActor(runtime);
        using var normalEntered = new ManualResetEventSlim();
        using var normalRelease = new ManualResetEventSlim();
        using var dirtyEntered = new ManualResetEventSlim();
        using var dirtyRelease = new ManualResetEventSlim();
        var acquired = NewSignal();
        var queued = NewSignal();
        var releaseBarrier = NewSignal();
        Task? normalWork = null, dirtyWork = null, barrierWork = null, probeWork = null, auxiliaryWork = null;
        Task? physicalDirty = null;
        int actorCalls = 0, auxiliaryCalls = 0;
        try
        {
            normalWork = normal.InvokeAsync(async _ =>
            {
                normalEntered.Set();
                Require(normalRelease.Wait(NormalBarrierNames.Deadline));
                await Task.CompletedTask;

                return true;
            });
            Require(normalEntered.Wait(NormalBarrierNames.Deadline));
            dirtyWork = dirty.InvokeAsync(async context =>
            {
                object kind = Enum.Parse(typeof(ProcessRuntime).Assembly.GetType(DirtyNativeTestNames.Kind, true)!, DirtyNativeTestNames.Cpu);
                Func<ProcessContext, IReadOnlyList<Term>, Term> body = (owner, _) =>
                {
                    Require(!DirtyNativeAccess.NormalTurn(owner));
                    Require(DirtyNativeAccess.Kind(owner) == DirtyNativeTestNames.Cpu);
                    dirtyEntered.Set();
                    Require(dirtyRelease.Wait(NormalBarrierNames.Deadline));

                    return Nil.Value;
                };
                Action<Task> retainActualSettlement = task => physicalDirty = task;
                object pending = typeof(ProcessRuntime).GetMethod(DirtyNativeTestNames.Schedule, DirtyNativeTestNames.Members)!
                    .Invoke(
                        runtime,
                        [context, kind, DirtyNativeTestNames.Runtime, DirtyNativeTestNames.Schedule,
                        Array.Empty<Term>(), body, retainActualSettlement]
                    )!;
                await (ValueTask<Term>)pending;

                return true;
            });
            Require(dirtyEntered.Wait(NormalBarrierNames.Deadline));
            barrierWork = requester.InvokeAsync(async context =>
            {
                Task<IDisposable> pending = Acquire(context);
                queued.TrySetResult();
                try
                {
                    using IDisposable lease = await pending;
                    Require(DirtyNativeAccess.NormalTurn(context));
                    acquired.TrySetResult();
                    await releaseBarrier.Task;
                    Require(DirtyNativeAccess.NormalTurn(context));
                    throw new InvalidOperationException(NormalBarrierNames.CallbackFailure);
                }
                catch (InvalidOperationException error) when (error.Message == NormalBarrierNames.CallbackFailure)
                {
                    return true;
                }
            });
            await queued.Task.WaitAsync(NormalBarrierNames.Deadline);
            Require(!acquired.Task.IsCompleted); // real other actor is physically blocked
            normalRelease.Set();
            await acquired.Task.WaitAsync(NormalBarrierNames.Deadline);
            probeWork = probe.InvokeAsync(async _ =>
            {
                Interlocked.Increment(ref actorCalls);
                await Task.CompletedTask;

                return true;
            });
            auxiliaryWork = Auxiliary(runtime, _ => Interlocked.Increment(ref auxiliaryCalls));
            dirtyRelease.Set();
            Require(physicalDirty is not null);
            await physicalDirty!.WaitAsync(NormalBarrierNames.Deadline);
            Require(!probeWork.IsCompleted && Volatile.Read(ref actorCalls) == 0);
            Require(!auxiliaryWork.IsCompleted && Volatile.Read(ref auxiliaryCalls) == 0);
            releaseBarrier.TrySetResult();
            await barrierWork.WaitAsync(NormalBarrierNames.Deadline);
            await probeWork.WaitAsync(NormalBarrierNames.Deadline);
            await auxiliaryWork.WaitAsync(NormalBarrierNames.Deadline);
            Require(actorCalls == 1 && auxiliaryCalls == 4);
        }
        finally
        {
            normalRelease.Set();
            dirtyRelease.Set();
            releaseBarrier.TrySetResult();
            // Attempt every started operation independently; never strand a
            // real blocked actor/worker if the first assertion or join fails.
            var errors = new List<Exception>();
            foreach (Task? task in new[] { normalWork, dirtyWork, barrierWork, probeWork, auxiliaryWork })
                if (task is not null)
                    try
                    {
                        await task.WaitAsync(NormalBarrierNames.Deadline);
                    }
                    catch (Exception error)
                    {
                        errors.Add(error);
                    }
            if (errors.Count != 0) throw new AggregateException(errors);
        }
    }

    internal static async Task ReentrantAndRetirement()
    {
        await using var runtime = new ProcessRuntime(4);
        await runtime.InitializeModulesAsync(_ => { });
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        await using var normal = new RuntimeNodeFoundationHostActor(runtime);
        await requester.InvokeAsync(async context =>
        {
            using IDisposable outer = await Acquire(context);
            bool rejected = false;
            try
            {
                using IDisposable nested = await Acquire(context);
            }
            catch (InvalidOperationException error) when (error.Message == NormalBarrierNames.Reentrant)
            {
                rejected = true;
            }
            Require(rejected && DirtyNativeAccess.NormalTurn(context));

            return true;
        });
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var queued = NewSignal();
        Task? blocked = null, pending = null;
        try
        {
            blocked = normal.InvokeAsync(async _ =>
            {
                entered.Set();
                Require(release.Wait(NormalBarrierNames.Deadline));
                await Task.CompletedTask;

                return true;
            });
            Require(entered.Wait(NormalBarrierNames.Deadline));
            pending = requester.InvokeAsync(async context =>
            {
                Task<IDisposable> wait = Acquire(context);
                queued.TrySetResult();
                bool retired = false;
                try
                {
                    using IDisposable lease = await wait;
                }
                catch (ObjectDisposedException)
                {
                    retired = true;
                }
                Require(retired);

                return true;
            });
            await queued.Task.WaitAsync(NormalBarrierNames.Deadline);
            object dispatcher = Dispatcher(runtime);
            _ = (Task)dispatcher.GetType().GetMethod(NormalBarrierNames.Retire, NormalBarrierNames.Members)!.Invoke(dispatcher, null)!;
            // The pending TCS must settle even while another actual turn stays
            // blocked. Otherwise runtime completion can never reach idle.
            await pending.WaitAsync(NormalBarrierNames.Deadline);
        }
        finally
        {
            release.Set();
            var failures = new List<Exception>();
            foreach (Task? task in new[] { blocked, pending })
                if (task is not null)
                    try
                    {
                        await task.WaitAsync(NormalBarrierNames.Deadline);
                    }
                    catch (Exception error)
                    {
                        failures.Add(error);
                    }
            if (failures.Count != 0) throw new AggregateException(failures);
        }
    }

    internal static async Task ConcurrentCancellation()
    {
        await using var runtime = new ProcessRuntime(4);
        await runtime.InitializeModulesAsync(_ => { });
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        await using var normal = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext firstContext = await first.Ready, secondContext = await second.Ready;
        using var normalEntered = new ManualResetEventSlim();
        using var normalRelease = new ManualResetEventSlim();
        using var firstEntered = new ManualResetEventSlim();
        using var secondEntered = new ManualResetEventSlim();
        using var publishBoth = new ManualResetEventSlim();
        var queuedFirst = NewSignal();
        var queuedSecond = NewSignal();
        var acquired = NewSignal();
        var release = NewSignal();
        Task? blocked = null, firstWork = null, secondWork = null;

        async Task<bool> Run(ProcessContext context, ManualResetEventSlim entered, TaskCompletionSource queued)
        {
            entered.Set();
            Require(publishBoth.Wait(NormalBarrierNames.Deadline));
            Task<IDisposable> waiting = Acquire(context);
            queued.TrySetResult();
            try
            {
                using IDisposable lease = await waiting;
                acquired.TrySetResult();
                await release.Task;

                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
        try
        {
            blocked = normal.InvokeAsync(async _ =>
            {
                normalEntered.Set();
                Require(normalRelease.Wait(NormalBarrierNames.Deadline));
                await Task.CompletedTask;

                return true;
            });
            Require(normalEntered.Wait(NormalBarrierNames.Deadline));
            firstWork = first.InvokeAsync(context => Run(context, firstEntered, queuedFirst));
            secondWork = second.InvokeAsync(context => Run(context, secondEntered, queuedSecond));
            Require(firstEntered.Wait(NormalBarrierNames.Deadline));
            Require(secondEntered.Wait(NormalBarrierNames.Deadline));
            publishBoth.Set();
            await Task.WhenAll(queuedFirst.Task, queuedSecond.Task).WaitAsync(NormalBarrierNames.Deadline);
            object dispatcher = Dispatcher(runtime);
            object barrier = dispatcher.GetType().GetField(NormalBarrierNames.Barrier, NormalBarrierNames.Members)!.GetValue(dispatcher)!;
            object scheduler = barrier.GetType().GetProperty(NormalBarrierNames.Scheduler, NormalBarrierNames.Members)!.GetValue(barrier)!;
            var canceled = (ProcessContext)scheduler.GetType().GetProperty(NormalBarrierNames.Owner, NormalBarrierNames.Members)!.GetValue(scheduler)!;
            Require(ReferenceEquals(canceled, firstContext) || ReferenceEquals(canceled, secondContext));
            DirtyNativeAccess.Cancel(canceled);
            Require(!acquired.Task.IsCompleted);
            normalRelease.Set();
            await acquired.Task.WaitAsync(NormalBarrierNames.Deadline);
            release.TrySetResult();
            await Task.WhenAll(firstWork, secondWork).WaitAsync(NormalBarrierNames.Deadline);
        }
        finally
        {
            normalRelease.Set();
            publishBoth.Set();
            release.TrySetResult();
            var failures = new List<Exception>();
            foreach (Task? task in new[] { blocked, firstWork, secondWork })
                if (task is not null)
                    try
                    {
                        await task.WaitAsync(NormalBarrierNames.Deadline);
                    }
                    catch (Exception error)
                    {
                        failures.Add(error);
                    }
            if (failures.Count != 0) throw new AggregateException(failures);
        }
    }

    private static async Task<IDisposable> Acquire(ProcessContext context)
    {
        object pending = typeof(ProcessRuntime).GetMethod(NormalBarrierNames.Acquire, NormalBarrierNames.Members)!
            .Invoke(context.Runtime, [context])!;
        var task = (Task)pending.GetType().GetMethod(NormalBarrierNames.AsTask)!.Invoke(pending, null)!;
        await task;

        return (IDisposable)task.GetType().GetProperty(NormalBarrierNames.Result)!.GetValue(task)!;
    }

    private static Task Auxiliary(ProcessRuntime runtime, Action<int> body)
    {
        object dispatcher = Dispatcher(runtime);
        object batch = dispatcher.GetType().GetMethod(NormalBarrierNames.PrepareAuxiliary, NormalBarrierNames.Members)!.Invoke(dispatcher, [body])!;
        batch.GetType().GetMethod(NormalBarrierNames.Publish, NormalBarrierNames.Members)!.Invoke(batch, null);

        return (Task)batch.GetType().GetProperty(NormalBarrierNames.Completion, NormalBarrierNames.Members)!.GetValue(batch)!;
    }

    private static object Dispatcher(ProcessRuntime runtime)
        => typeof(ProcessRuntime).GetField(NormalBarrierNames.Dispatcher, NormalBarrierNames.Members)!.GetValue(runtime)!;

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(NormalBarrierNames.Failure);
    }
}
