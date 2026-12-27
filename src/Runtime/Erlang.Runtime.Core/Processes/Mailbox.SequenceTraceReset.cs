namespace Erlang;

public sealed partial class Mailbox
{
    private long sequenceResetRevision;

    internal long SequenceResetRevision => Volatile.Read(ref sequenceResetRevision);

    // Caller holds the runtime gate. Keep the message, ordering, admissions and receive cursors.
    // Each removal records this revision before dropping the mailbox gate, so an in-flight trace
    // preparation cannot reinstall a token after reset.
    internal void ResetSequenceTrace()
    {
        lock (gate)
        {
            Interlocked.Increment(ref sequenceResetRevision);
            for (var node = messages.First; node is not null; node = node.Next)
            {
                Entry entry = node.Value;
                if (entry.TraceToken is null && entry.DistributionTraceToken is null && !entry.PreserveTrace)
                    continue;
                node.Value = entry with { TraceToken = null, DistributionTraceToken = null, PreserveTrace = false };
                entry.Custody593?.RetireSequenceRoot();
                mutationRevision++;
            }
        }
    }
}
