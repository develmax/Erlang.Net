namespace Erlang;

public sealed partial class ProcessRuntime
{
    private async ValueTask<ProcessInfoSnapshot> CaptureReductions(
        ProcessContext requester,
        Pid target,
        IReadOnlyList<ProcessInfoItem> keys,
        bool singleton
    )
    {
        Task<long> boundary;
        ProcessContext observed;
        lock (gate)
        {
            if (!processes.TryGetValue(target, out var process))
                return new();
            observed = process;
            boundary = actorDispatcher.ObserveReductions(process);
        }
        if (!boundary.IsCompleted)
        {
            // Unlike an owner-signal query, a natural schedule-out can be
            // directly followed by an indefinite await with no mailbox read.
            // Wait only for this selection, even for a CPU-bound peer that
            // immediately becomes runnable again. Never hold R or D here.
            bool waiting = requester.WaitingForMessage;
            requester.WaitingForMessage = true;
            try
            {
                await requester.Mailbox.WaitForControlCompletion(
                    Task.WhenAny(boundary, observed.Done.Task),
                    requester.Cancellation
                );
            }
            finally
            {
                requester.WaitingForMessage = waiting;
            }
            requester.Cancellation.ThrowIfCancellationRequested();
            if (!boundary.IsCompleted)
                return new();
        }
        var snapshot = new ProcessInfoSnapshot { ReductionCount = await boundary };
        FillProcessInfoSnapshot601(
            snapshot,
            target,
            keys,
            singleton
        );

        return snapshot;
    }
}
