namespace Erlang;

internal sealed partial class RuntimeProcessTaskScheduler
{
    private int previousStatisticsLane;

    // Access under the dispatcher gate. A single witness serves all readers
    // of this selection and holds no reference to a requesting process.
    private TaskCompletionSource<long>? reductionBoundary;

    internal Task<long> ObserveReductions(bool retained)
    {
        if (!Running && !retained) return Task.FromResult(Owner.CumulativeReductions);
        reductionBoundary ??= new(TaskCreationOptions.RunContinuationsAsynchronously);

        return reductionBoundary.Task;
    }

    internal void CompleteReductionObservation()
    {
        reductionBoundary?.TrySetResult(Owner.CumulativeReductions);
        reductionBoundary = null;
    }

    // Called under the dispatcher gate immediately after Select + DequeueWork.
    // Epoch groups continuation priority; it is not a dispatch identity.
    internal void RecordSelectedProcessDispatch(RuntimeScheduledTask work, int lane)
    {
        if (Role != RuntimeActorRole.Guest
            || Volatile.Read(ref Owner.Terminated)
            || Owner.Cancellation.IsCancellationRequested
            || work.Task.IsCanceled
            || work.Task.IsCompleted)
            return;

        Owner.Runtime.Statistics.RecordSelectedProcessDispatch(Owner, lane, ref previousStatisticsLane);
    }
}
