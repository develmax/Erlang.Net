namespace Erlang;

// Each physical Entry owns a distinct handle. Deferred copies in this SAME
// mailbox may share work, but never the handle's disposal latch.
internal sealed class MailboxEntryCustody : IDisposable
{
    private readonly MailboxPayloadLease work;
    private IDisposable? borrowed;
    private int released;
    private readonly bool original;

    internal MailboxEntryCustody(MailboxPayloadLease work)
    {
        this.work = work;
        original = true;
    }

    private MailboxEntryCustody(MailboxPayloadLease work, bool original)
    {
        this.work = work;
        this.original = original;
    }

    internal MailboxGraphSnapshot? Graph => work.Graph;
    internal Term? ObservationValue => work.ObservationValue;
    internal MailboxMessageFragment? RecipientFragment => work.RecipientFragment;

    internal IDisposable BorrowOperation() => work.BorrowOperation();

    internal void RetireSequenceRoot() => work.RetireSequenceRoot();

    internal MailboxPreparedLoaderRead? BorrowPreparedRead292(ProcessRuntime runtime, Term value, IDisposable? operation)
    {
        return MailboxPreparedLoaderRead.TryCreate(
            runtime,
            value,
            work,
            operation
        );
    }

    internal bool IsRecipient817(MailboxRetirementTracker tracker)
        => ReferenceEquals(work.RecipientTracker, tracker);

    internal void Publish() => work.MarkPublished593();

    internal MailboxEntryCustody CloneForSameMailbox()
    {
        var result = new MailboxEntryCustody(work, false);
        result.borrowed = work.BorrowOperation();

        return result;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref released, 1) != 0)
            return;

        if (original)
            work.ReleaseOwner();
        else
            Interlocked.Exchange(ref borrowed, null)?.Dispose();
    }
}
