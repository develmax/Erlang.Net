using Erlang;

namespace Erlang.Tests;

internal static class NifAdmissionChecks
{
    internal static Task GateActorExit() => WithRuntime(async runtime =>
    {
        foreach (bool queued in new[] { false, true })
        {
            IDisposable? host = null;
            int delivered = 0, nonHost = 0;
            try
            {
                if (queued)
                    host = await NifAdmissionAccess.Acquire(CancellationToken.None, static () => { });
                object? holder = NifAdmissionAccess.Owner();
                var captured = Signal<(ProcessContext Context, NifAdmissionAwaiter Admission)>();
                ProcessHandle actor = runtime.Spawn(context =>
                {
                    NifAdmissionAwaiter admission = NifAdmissionAccess.Acquire(
                        CancellationToken.None,
                        () =>
                    {
                        Interlocked.Increment(ref delivered);
                        if (NifAdmissionAccess.Actor is not null) Interlocked.Increment(ref nonHost);
                    }
                    );
                    Require(queued ? !NifAdmissionAccess.Ready(admission).IsCompleted
                        : NifAdmissionAccess.Ready(admission).IsCompletedSuccessfully);
                    captured.TrySetResult((context, admission));

                    return ValueTask.FromResult<Term>(Nil.Value);
                });
                var observation = await captured.Task.WaitAsync(NifAdmissionNames.Deadline);
                await actor.Completion.WaitAsync(NifAdmissionNames.Deadline);
                Require(observation.Context.Cancellation.IsCancellationRequested);
                await FailedHostDelivery(observation.Admission);
                Require(delivered == 1 && nonHost == 0 && NifAdmissionAccess.Waiting == 0);
                Require(ReferenceEquals(NifAdmissionAccess.Owner(), holder));
            }
            finally
            {
                host?.Dispose();
            }
            await ReusableGate();
        }
    });

    internal static Task ClaimedScope() => WithRuntime(async runtime =>
    {
        var scopePlan = NifAdmissionAccess.PrepareScope();
        using var release = new ManualResetEventSlim();
        using var requestCancellation = new CancellationTokenSource();
        using var probeCancellation = new CancellationTokenSource();
        var entered = Signal<object>();
        var physicalDone = Signal<bool>();
        ProcessContext? actual = null;
        ProcessHandle target = runtime.Spawn(async context =>
        {
            actual = context;
            try
            {
                using IDisposable permit = await NifAdmissionAccess.Acquire(requestCancellation.Token, static () => { });
                Require(ReferenceEquals(NifAdmissionAccess.Actor, context));
                scopePlan.Enter(permit, scopePlan.Box);
                try
                {
                    entered.TrySetResult(permit);
                    Require(release.Wait(NifAdmissionNames.Deadline));
                    Require(ReferenceEquals(NifAdmissionAccess.Owner(), permit));
                    Require(NifAdmissionAccess.State(permit) == NifAdmissionNames.EnteredState);
                }
                finally
                {
                    ((IDisposable)scopePlan.Box).Dispose();
                }
                Require(NifAdmissionAccess.State(permit) == NifAdmissionNames.ClaimedState);
            }
            catch (Exception error)
            {
                physicalDone.TrySetException(error);
                throw;
            }
            finally
            {
                physicalDone.TrySetResult(true);
            }

            return Nil.Value;
        });
        Task? probe = null;
        try
        {
            object holder = await entered.Task.WaitAsync(NifAdmissionNames.Deadline);
            probe = FailedHostDelivery(NifAdmissionAccess.Acquire(probeCancellation.Token, static () => { }));
            Require(SpinWait.SpinUntil(() => NifAdmissionAccess.Waiting > 0, NifAdmissionNames.Deadline));
            requestCancellation.Cancel();
            ProcessHandle killer = runtime.Spawn(context =>
            {
                runtime.Exit(context, target.Pid, Term.A(NifAdmissionNames.Kill));

                return ValueTask.FromResult<Term>(Nil.Value);
            });
            await killer.Completion.WaitAsync(NifAdmissionNames.Deadline);
            Require(actual!.Cancellation.IsCancellationRequested);
            Require(ReferenceEquals(NifAdmissionAccess.Owner(), holder));
            Require(NifAdmissionAccess.State(holder) == NifAdmissionNames.EnteredState);
            Require(!probe.IsCompleted);
            probeCancellation.Cancel();
            await probe.WaitAsync(NifAdmissionNames.Deadline);
            Require(ReferenceEquals(NifAdmissionAccess.Owner(), holder));
        }
        finally
        {
            probeCancellation.Cancel();
            release.Set();
            await Settle(physicalDone.Task, probe, target.Completion);
        }
        await ReusableGate();
    });

    internal static Task BarrierActorExit() => WithRuntime(async runtime =>
    {
        int delivered = 0, nonHost = 0;
        var captured = Signal<(ProcessContext Context, NifAdmissionAwaiter Admission)>();
        ProcessHandle actor = runtime.Spawn(async context =>
        {
            using IDisposable permit = await NifAdmissionAccess.Acquire(CancellationToken.None, static () => { });
            NifAdmissionAwaiter admission = NifAdmissionAccess.Barrier(
                context,
                () =>
            {
                Interlocked.Increment(ref delivered);
                if (NifAdmissionAccess.Actor is not null) Interlocked.Increment(ref nonHost);
            }
            );
            // Await only the real producer readiness, without claiming its grant.
            await NifAdmissionAccess.Ready(admission);
            Require(ReferenceEquals(NifAdmissionAccess.Actor, context));
            captured.TrySetResult((context, admission));

            return Nil.Value;
        });
        var observation = await captured.Task.WaitAsync(NifAdmissionNames.Deadline);
        await actor.Completion.WaitAsync(NifAdmissionNames.Deadline);
        Require(observation.Context.Cancellation.IsCancellationRequested);
        await FailedHostDelivery(observation.Admission);
        Require(delivered == 1 && nonHost == 0);
        await NormalProgress(runtime);
        await ReusableGate();
    });

    internal static Task PendingBarrierCancellation() => WithRuntime(async runtime =>
    {
        using var blockerRelease = new ManualResetEventSlim();
        var blockerEntered = Signal<bool>();
        var captured = Signal<(ProcessContext Context, NifAdmissionAwaiter Admission)>();
        var requesterSettled = Signal<bool>();
        int delivered = 0, nonHost = 0;
        ProcessHandle blocker = runtime.Spawn(context =>
        {
            blockerEntered.TrySetResult(true);
            Require(blockerRelease.Wait(NifAdmissionNames.Deadline));

            return ValueTask.FromResult<Term>(Nil.Value);
        });
        ProcessHandle? requester = null;
        try
        {
            await blockerEntered.Task.WaitAsync(NifAdmissionNames.Deadline);
            requester = runtime.Spawn(async context =>
            {
                try
                {
                    using IDisposable permit = await NifAdmissionAccess.Acquire(CancellationToken.None, static () => { });
                    NifAdmissionAwaiter? admission = null;
                    admission = NifAdmissionAccess.Barrier(
                        context,
                        () =>
                    {
                        Interlocked.Increment(ref delivered);
                        if (NifAdmissionAccess.Actor is not null) Interlocked.Increment(ref nonHost);
                    },
                        () => captured.TrySetResult((context, admission!))
                    );
                    Require(!NifAdmissionAccess.Ready(admission).IsCompleted);
                    try
                    {
                        using IDisposable impossible = await admission;
                        throw new InvalidOperationException(NifAdmissionNames.Broken);
                    }
                    catch (OperationCanceledException) { }
                }
                catch (Exception error)
                {
                    requesterSettled.TrySetException(error);
                    throw;
                }
                finally
                {
                    requesterSettled.TrySetResult(true);
                }

                return Nil.Value;
            });
            var observation = await captured.Task.WaitAsync(NifAdmissionNames.Deadline);
            DirtyNativeAccess.Cancel(observation.Context);
            await requesterSettled.Task.WaitAsync(NifAdmissionNames.Deadline);
            int observedDelivered = Volatile.Read(ref delivered);
            int observedNonHost = Volatile.Read(ref nonHost);
            if (observedDelivered != 1 || observedNonHost != 0)
                throw new InvalidOperationException(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    NifAdmissionNames.PendingFailure,
                    observedDelivered,
                    observedNonHost,
                    observation.Context.Cancellation.IsCancellationRequested,
                    NifAdmissionAccess.Ready(observation.Admission).IsCompleted
                ));
        }
        finally
        {
            blockerRelease.Set();
            await Settle(blocker.Completion, requester?.Completion);
        }
        await NormalProgress(runtime);
        await ReusableGate();
    });

    private static async Task FailedHostDelivery(NifAdmissionAwaiter admission)
    {
        bool failed = false;
        try
        {
            using IDisposable unexpected = await admission;
        }
        catch (OperationCanceledException)
        {
            failed = true;
        }
        Require(failed);
    }

    private static async Task ReusableGate()
    {
        using IDisposable permit = await NifAdmissionAccess.Acquire(CancellationToken.None, static () => { });
        Require(ReferenceEquals(NifAdmissionAccess.Owner(), permit));
        Require(NifAdmissionAccess.Waiting == 0);
    }

    private static async Task NormalProgress(ProcessRuntime runtime)
    {
        var progressed = Signal<bool>();
        ProcessHandle actor = runtime.Spawn(context =>
        {
            progressed.TrySetResult(true);

            return ValueTask.FromResult<Term>(Nil.Value);
        });
        await progressed.Task.WaitAsync(NifAdmissionNames.Deadline);
        await actor.Completion.WaitAsync(NifAdmissionNames.Deadline);
    }

    private static async Task WithRuntime(Func<ProcessRuntime, Task> body)
    {
        var runtime = new ProcessRuntime(2);
        Exception? primary = null, cleanup = null;
        try
        {
            await runtime.InitializeModulesAsync(_ => { });
            await body(runtime);
        }
        catch (Exception error)
        {
            primary = error;
        }
        try
        {
            await runtime.DisposeAsync().AsTask().WaitAsync(NifAdmissionNames.Deadline);
        }
        catch (Exception error)
        {
            cleanup = error;
        }
        if (primary is not null && cleanup is not null) throw new AggregateException(primary, cleanup);
        if (primary is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(primary).Throw();
        if (cleanup is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
    }

    private static async Task Settle(params Task?[] tasks)
    {
        var errors = new List<Exception>();
        foreach (Task? task in tasks)
            if (task is not null)
                try
                {
                    await task.WaitAsync(NifAdmissionNames.Deadline);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
        if (errors.Count != 0) throw new AggregateException(errors);
    }

    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(NifAdmissionNames.Broken);
    }
}
