namespace Erlang;

internal sealed partial class RuntimeActorDispatcher
{
    private readonly SemaphoreSlim switchSerial = new(1, 1);
    private SchedulerStrategy strategy;
    private int savedOnline;
    private SwitchRequest? pendingSwitch;

    private sealed class SwitchRequest(SchedulerStrategy target, uint seed, CancellationToken cancellation)
    {
        internal SchedulerStrategy Target { get; } = target;
        internal uint Seed { get; } = seed;
        internal CancellationToken Cancellation { get; } = cancellation;
        internal TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // Worker lifecycle probes activate this exact signature through reflection.
    internal RuntimeActorDispatcher(
        int capacity,
        RuntimeUserCpuAccounting? userCpu,
        RuntimeMicrostateAccounting? microstates,
        bool deferNormalWorkerStart,
        RuntimeWorkerCreationPolicy? creation
    )
        : this(
            capacity,
            userCpu,
            microstates,
            deferNormalWorkerStart,
            creation,
            SchedulerStrategy.CompatibleScheduler,
            0
        )
    {
    }

    internal SchedulerStrategy Strategy
    {
        get
        {
            lock (gate)
                return strategy;
        }
    }

    internal async Task SwitchSchedulerAsync(SchedulerStrategy target, uint seed, CancellationToken cancellation)
    {
        if (!Enum.IsDefined(target))
            throw new ArgumentOutOfRangeException(nameof(target));
        await switchSerial.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var request = new SwitchRequest(target, seed, cancellation);
            using var registration = cancellation.UnsafeRegister(_ => CancelSwitch(request), null);
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(retiring, this);
                cancellation.ThrowIfCancellationRequested();
                if (target == strategy && strategy != SchedulerStrategy.DeterministicScheduler)
                    return;

                pendingSwitch = request;
                StartWorkers();
            }
            await request.Done.Task.ConfigureAwait(false);
        }
        finally
        {
            switchSerial.Release();
        }
    }

    private void CancelSwitch(SwitchRequest request)
    {
        lock (gate)
        {
            if (!ReferenceEquals(pendingSwitch, request))
                return;
            CompleteCancellation(request);
            StartWorkers();
        }
    }

    // Called under gate. The caller is responsible for resuming dispatch.
    private void CompleteCancellation(SwitchRequest request)
    {
        pendingSwitch = null;
        request.Done.TrySetCanceled(request.Cancellation);
    }

    private void FailSwitch(Exception error)
    {
        var request = pendingSwitch;
        pendingSwitch = null;
        request?.Done.TrySetException(error);
    }

    // Called under gate by StartWorkers. Existing turns can finish and enqueue
    // continuations. No new guest turn starts until all previous ones have left.
    private void AdvanceSwitch()
    {
        var request = pendingSwitch!;
        if (onlineRequests.Count != 0 || onlineChange is not null || normalRequests696.Count != 0)
        {
            FailSwitch(new InvalidOperationException(ProcessSchedulerNames.SwitchConflict));

            return;
        }
        if (lanes.Any(lane => lane.Running is not null))
            return;
        if (request.Target == SchedulerStrategy.DeterministicScheduler &&
            members.Any(actor => actor.Owner.SchedulerBinding > ProcessSchedulerNames.First))
        {
            FailSwitch(new InvalidOperationException(ProcessSchedulerNames.BoundActor));

            return;
        }

        // The token may be signaled before its callback can acquire gate.
        // StartWorkers is already in progress here, so do not reenter it.
        if (request.Cancellation.IsCancellationRequested)
        {
            CompleteCancellation(request);

            return;
        }

        SetStrategy(request.Target, request.Seed);
        pendingSwitch = null;
        request.Done.TrySetResult();
    }

    private void SetStrategy(SchedulerStrategy target, uint seed)
    {
        if (target != strategy)
        {
            if (target == SchedulerStrategy.DeterministicScheduler)
            {
                savedOnline = OnlineCount;
                ApplyOnline(ProcessSchedulerNames.First);
            }
            else if (strategy == SchedulerStrategy.DeterministicScheduler)
            {
                ApplyOnline(savedOnline);
            }
        }

        strategy = target;
        optimized = target == SchedulerStrategy.OptimizedScheduler;
        nextLane = 0;
        scheduleState = target == SchedulerStrategy.DeterministicScheduler ? seed : 0;
    }

    private void ValidateDeterministicLane(int lane)
    {
        if (strategy == SchedulerStrategy.DeterministicScheduler && lane > ProcessSchedulerNames.First)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
    }
}
