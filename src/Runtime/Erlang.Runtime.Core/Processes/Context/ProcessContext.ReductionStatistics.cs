namespace Erlang;

public sealed partial class ProcessContext
{
    private long normalTurnReductions;

    // Process-local charges are immediately visible to self. Run queues
    // publish a process's work at schedule-out (erl_process.c:9749).
    private void ChargeScheduledReductions(int count)
    {
        if (DirtyNativeThread.Read(this) != DirtyNativeKind.Normal)
            DirtyNativeThread.ChargeReductions(count);
        else if (RuntimeActorExecutionTurn.IsOwnedBy(this))
            Interlocked.Add(ref normalTurnReductions, count);
        else
            // An out-of-turn host call has no subsequent dispatch to retire.
            Runtime.Statistics.CommitProcessReductions(count, dirty: false);
    }

    internal void CommitNormalReductions()
        => Runtime.Statistics.CommitNormalReductions(ref normalTurnReductions);
}
