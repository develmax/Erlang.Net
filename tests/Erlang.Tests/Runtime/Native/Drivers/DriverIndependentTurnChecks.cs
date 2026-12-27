using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static class DriverIndependentTurnChecks
{
    internal static async Task NewlyAvailableLane()
    {
        await using var runtime = new ProcessRuntime(DriverIndependentTurnNames.Lanes);
        using var owner = runtime.AcquireDriverDispatcher422();
        TimeSpan deadline = DriverIndependentTurnNames.Deadline;
        using var timeout = new CancellationTokenSource(deadline);
        await runtime.InitializeModulesAsync(_ => { });
        while (runtime.TryObserve() is not { Busy: 0, Ready: 0 })
        {
            timeout.Token.ThrowIfCancellationRequested();
            await Task.Yield();
        }

        var first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task Hold(TaskCompletionSource<int> entered, TaskCompletionSource release)
            => runtime.DispatchDriverPort422(owner, () =>
            {
                entered.TrySetResult(DriverPortDispatchPermit.SelectedLane(runtime));

                return release.Task;
            });

        Task blocked = Hold(first, releaseFirst);
        Task finishing = Task.CompletedTask;
        Task dependent = Task.CompletedTask;
        Task pinned = Task.CompletedTask;
        int[] visits = new int[DriverIndependentTurnNames.Lanes];
        int observed = 0;
        try
        {
            int held = await first.Task.WaitAsync(deadline);
            finishing = Hold(second, releaseSecond);
            int available = await second.Task.WaitAsync(deadline);
            var batch = runtime.PrepareEtsAllLanes420(lane => Interlocked.Increment(ref visits[lane - ProcessSchedulerNames.First]));
            batch.Publish();
            pinned = batch.Completion;
            // At admission both physical lanes are occupied. The round-robin
            // fallback queues this job behind the first, still blocked turn.
            dependent = runtime.DispatchDriverPort422(owner, () =>
            {
                observed = DriverPortDispatchPermit.SelectedLane(runtime);

                return Task.CompletedTask;
            });
            releaseSecond.TrySetResult();
            await finishing.WaitAsync(deadline);
            await dependent.WaitAsync(deadline);
            if (held == available || observed != available || blocked.IsCompleted || pinned.IsCompleted)
                throw new InvalidOperationException(DriverIndependentTurnNames.Failure);
        }
        finally
        {
            releaseFirst.TrySetResult();
            releaseSecond.TrySetResult();
            await Task.WhenAll(
                blocked,
                finishing,
                dependent,
                pinned
            ).WaitAsync(deadline);
        }
        if (visits.Any(count => count != 1))
            throw new InvalidOperationException(DriverIndependentTurnNames.Failure);
    }

    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(3);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        using var owner = (IDisposable)typeof(ProcessRuntime).GetMethod(DriverIndependentTurnNames.Acquire, flags)!.Invoke(runtime, null)!;
        MethodInfo dispatch = typeof(ProcessRuntime).GetMethod(DriverIndependentTurnNames.Dispatch, flags)!;
        MethodInfo require = typeof(ProcessRuntime).Assembly.GetType(DriverIndependentTurnNames.Permit)!
            .GetMethod(DriverIndependentTurnNames.Require, BindingFlags.Static | BindingFlags.NonPublic)!;

        Task Queue(Func<Task> body) => (Task)dispatch.Invoke(runtime, [owner, body])!;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = Queue(() =>
        {
            require.Invoke(null, [runtime]);
            entered.TrySetResult();

            return release.Task;
        });
        Task pending = Task.CompletedTask;
        try
        {
            await entered.Task.WaitAsync(DriverIndependentTurnNames.Deadline);
            // Cross the round-robin boundary while the first real lane stays
            // occupied. The third independent turn used to queue behind it.
            for (int index = 0; index < 3; index++)
            {
                pending = Queue(() =>
                {
                    require.Invoke(null, [runtime]);

                    return Task.CompletedTask;
                });
                await pending.WaitAsync(DriverIndependentTurnNames.Deadline);
            }
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(held, pending).WaitAsync(DriverIndependentTurnNames.Deadline);
        }
    }
}
