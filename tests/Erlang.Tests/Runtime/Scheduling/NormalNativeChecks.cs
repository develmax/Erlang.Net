namespace Erlang.Tests;

// Component controls for real dispatcher/typed admission. Physical NIF branch
// integration is tested separately; these do not claim execution of a DLL.
internal static class NormalNativeChecks
{
    internal static async Task CountedHostAndSameContext()
    {
        await using var runtime = new ProcessRuntime(4);
        await runtime.InitializeModulesAsync(_ => { });
        await using var host = new RuntimeNodeFoundationHostActor(runtime);
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext hostContext = await host.Ready;
        using var held = new ManualResetEventSlim();
        using var releaseHost = new ManualResetEventSlim();
        var queuedBarrier = Signal();
        var acquiredBarrier = Signal();
        var releaseBarrier = Signal();
        Task? hostWork = null, barrierWork = null, impersonator = null;
        int entered = 0;
        Exception? primary = null;
        try
        {
            hostWork = Task.Run(() =>
            {
                using var admission = NormalNativeAccess.Enter(hostContext);
                held.Set();
                NormalNativeAccess.Require(releaseHost.Wait(NormalNativeNames.Deadline));
            });
            NormalNativeAccess.Require(held.Wait(NormalNativeNames.Deadline));
            NormalNativeAccess.Require(NormalNativeAccess.Counts(runtime) == (1, 0));
            barrierWork = requester.InvokeAsync(async context =>
            {
                Task<IDisposable> wait = NormalNativeAccess.Barrier(context);
                queuedBarrier.TrySetResult();
                using IDisposable barrier = await wait;
                using (NormalNativeAccess.Enter(context))
                    NormalNativeAccess.Require(NormalNativeAccess.Counts(runtime) == (0, 0));
                // Task.Run copies this actor's ExecutionContext, but never its
                // actual ThreadStatic turn. SAME context must still be queued.
                impersonator = Task.Run(() =>
                {
                    using var admission = NormalNativeAccess.Enter(context);
                    Interlocked.Increment(ref entered);
                });
                acquiredBarrier.TrySetResult();
                await releaseBarrier.Task;

                return true;
            });
            await queuedBarrier.Task.WaitAsync(NormalNativeNames.Deadline);
            NormalNativeAccess.Require(!acquiredBarrier.Task.IsCompleted);
            releaseHost.Set();
            await acquiredBarrier.Task.WaitAsync(NormalNativeNames.Deadline);
            await NormalNativeAccess.WaitCounts(runtime, 0, 1);
            NormalNativeAccess.Require(entered == 0 && !impersonator!.IsCompleted);
            releaseBarrier.TrySetResult();
            await Task.WhenAll(hostWork, barrierWork, impersonator!).WaitAsync(NormalNativeNames.Deadline);
            NormalNativeAccess.Require(entered == 1 && NormalNativeAccess.Counts(runtime) == (0, 0));
        }
        catch (Exception failure)
        {
            primary = failure;
            throw;
        }
        finally
        {
            releaseHost.Set();
            releaseBarrier.TrySetResult();
            await Settle(
                primary,
                hostWork,
                barrierWork,
                impersonator
            );
        }
    }

    internal static async Task PendingAuxiliaryContinuation()
    {
        await using var runtime = new ProcessRuntime(4);
        await runtime.InitializeModulesAsync(_ => { });
        await using var host = new RuntimeNodeFoundationHostActor(runtime);
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext context = await host.Ready;
        using var auxiliaryEntered = new ManualResetEventSlim();
        using var releaseAuxiliary = new ManualResetEventSlim();
        var queued = Signal();
        var granted = Signal();
        var releaseBarrier = Signal();
        Task? auxiliary = null, barrier = null;
        int first = 0, nativeEntries = 0;
        Exception? primary = null;
        try
        {
            auxiliary = NormalNativeAccess.Auxiliary(
                runtime,
                _ =>
            {
                if (Interlocked.Increment(ref first) != 1) return;
                auxiliaryEntered.Set();
                NormalNativeAccess.Require(releaseAuxiliary.Wait(NormalNativeNames.Deadline));
                // This genuine auxiliary awaits a continuation on another real
                // managed thread. Queue-on-PENDING creates a drain cycle.
                Task.Run(() =>
                {
                    using var entry = NormalNativeAccess.Enter(context);
                    Interlocked.Increment(ref nativeEntries);
                }).GetAwaiter().GetResult();
            }
            );
            NormalNativeAccess.Require(auxiliaryEntered.Wait(NormalNativeNames.Deadline));
            barrier = requester.InvokeAsync(async owner =>
            {
                Task<IDisposable> waiting = NormalNativeAccess.Barrier(owner);
                queued.TrySetResult();
                using var entry = await waiting;
                granted.TrySetResult();
                await releaseBarrier.Task;

                return true;
            });
            await queued.Task.WaitAsync(NormalNativeNames.Deadline);
            NormalNativeAccess.Require(!granted.Task.IsCompleted);
            releaseAuxiliary.Set();
            await granted.Task.WaitAsync(NormalNativeNames.Deadline);
            NormalNativeAccess.Require(nativeEntries == 1);
        }
        catch (Exception failure)
        {
            primary = failure;
            throw;
        }
        finally
        {
            releaseAuxiliary.Set();
            releaseBarrier.TrySetResult();
            // A negative control must also release a queued off-turn entry.
            DirtyNativeAccess.Cancel(context);
            await Settle(primary, auxiliary, barrier);
        }
    }

    internal static async Task QueuedCancellationAndEarlyClose()
    {
        await using var runtime = new ProcessRuntime(4);
        await runtime.InitializeModulesAsync(_ => { });
        await using var canceledHost = new RuntimeNodeFoundationHostActor(runtime);
        await using var closedHost = new RuntimeNodeFoundationHostActor(runtime);
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext canceledContext = await canceledHost.Ready, closedContext = await closedHost.Ready;
        var acquired = Signal();
        var release = Signal();
        Task? barrier = null, canceled = null, closed = null;
        Exception? primary = null;
        try
        {
            barrier = requester.InvokeAsync(async context =>
            {
                using var lease = await NormalNativeAccess.Barrier(context);
                acquired.TrySetResult();
                await release.Task;

                return true;
            });
            await acquired.Task.WaitAsync(NormalNativeNames.Deadline);
            canceled = Task.Run(() =>
            {
                bool failed = false;
                try
                {
                    using var lease = NormalNativeAccess.Enter(canceledContext);
                }
                catch (OperationCanceledException)
                {
                    failed = true;
                }
                NormalNativeAccess.Require(failed);
            });
            await NormalNativeAccess.WaitCounts(runtime, 0, 1);
            DirtyNativeAccess.Cancel(canceledContext);
            await canceled.WaitAsync(NormalNativeNames.Deadline);
            closed = Task.Run(() =>
            {
                bool failed = false;
                try
                {
                    using var lease = NormalNativeAccess.Enter(closedContext);
                }
                catch (ObjectDisposedException)
                {
                    failed = true;
                }
                NormalNativeAccess.Require(failed);
            });
            await NormalNativeAccess.WaitCounts(runtime, 0, 1);
            await NormalNativeAccess.Close(runtime).WaitAsync(NormalNativeNames.Deadline);
            await closed.WaitAsync(NormalNativeNames.Deadline);
            // Early NIF shutdown has settled Host admission while the actual
            // exclusive owner remains held; late dispatcher close cannot fake it.
            NormalNativeAccess.Require(!barrier.IsCompleted && NormalNativeAccess.Counts(runtime) == (0, 0));
        }
        catch (Exception failure)
        {
            primary = failure;
            throw;
        }
        finally
        {
            release.TrySetResult();
            await Settle(
                primary,
                barrier,
                canceled,
                closed
            );
        }
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task Settle(Exception? primary, params Task?[] tasks)
    {
        var failures = new List<Exception>();
        foreach (var task in tasks)
            if (task is not null)
                try
                {
                    await task.WaitAsync(NormalNativeNames.Deadline);
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
        if (failures.Count != 0)
        {
            if (primary is not null) failures.Insert(0, primary);
            throw new AggregateException(failures);
        }
    }
}
