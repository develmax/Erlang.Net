namespace Erlang;

// One queue-owner reference plus temporary selector-operation references.
// Last release only schedules; it never runs backing callbacks under mailbox
// or runtime monitors. Registry capture validates actual typed producers.
internal sealed class MailboxPayloadLease : IThreadPoolWorkItem
{
    private readonly RuntimeMailboxRootOwner owner;
    private int suspensionAckCleanup172;
    internal bool SuspensionAckCleanup172 => Volatile.Read(ref suspensionAckCleanup172) != 0;

    internal void MarkSuspensionAckCleanup172()
    {
        Volatile.Write(ref suspensionAckCleanup172, 1);
        owner.NotifySuspensionAck172();
    }

    internal RuntimeMailboxRootOwner Owner593 => owner;
    private IDisposable? backing;
    private ModuleLiteralRoots? literalRoots801;
    internal ModuleLiteralRoots? LiteralRoots801 => literalRoots801 ?? Graph?.LiteralRoots801;

    internal void AttachLiteralRoots801(ModuleLiteralRoots? roots) => literalRoots801 = roots;

    private MailboxMessageFragment? recipientFragment;
    internal MailboxMessageFragment? RecipientFragment => Volatile.Read(ref recipientFragment);
    private MailboxRetirementTracker? expectedRecipient;
    internal Term? ObservationValue { get; private set; }

    internal void AttachRecipientPreparation(MailboxMessageFragment fragment, MailboxRetirementTracker recipient)
    {
        recipientFragment = fragment;
        expectedRecipient = recipient;
    }

    internal MailboxMessageFragment? TakeRecipientPreparation(MailboxRetirementTracker recipient)
        => ReferenceEquals(expectedRecipient, recipient) ? Interlocked.Exchange(ref recipientFragment, null) : null;

    internal void AttachRecipientFragment(MailboxMessageFragment fragment, Term? observationValue)
    {
        recipientFragment = fragment;
        ObservationValue = observationValue;
    }

    internal MailboxRetirementTracker? RecipientTracker { get; private set; }

    internal void BindRecipient(MailboxRetirementTracker tracker)
    {
        if (RecipientTracker is not null) throw new InvalidOperationException(MailboxCustodyNames.AlreadyPublished);
        tracker.Register(this);
        RecipientTracker = tracker;
    }

    private int references = 1, ownerReleased, ready, executing, queueSettled;
    private int retiringSequenceRoot;
    private Exception? schedulingFailure;
    internal readonly LinkedListNode<MailboxPayloadLease> Link;
    internal readonly LinkedListNode<MailboxPayloadLease> RecipientLink;
    internal readonly LinkedListNode<MailboxPayloadLease> PublicationLink593;
    private int registered593, published593;
    internal Exception? ScopeCleanupFailure593 { get; set; }
    internal bool Registered593 => Volatile.Read(ref registered593) != 0;
    internal bool Published593 => Volatile.Read(ref published593) != 0;

    internal void MarkRegistered593() => Volatile.Write(ref registered593, 1);

    internal void MarkPublished593() => Volatile.Write(ref published593, 1);

    internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Ready => Volatile.Read(ref ready) != 0;
    internal bool Executing => Volatile.Read(ref executing) != 0;
    internal Exception? Failure { get; private set; }
    internal Exception? RetirementFailure { get; private set; }
    internal IEnumerable<Exception> Failures => new[]
    {
        Volatile.Read(ref schedulingFailure),
        RetirementFailure,
        Failure
    }
        .OfType<Exception>()
        .Distinct<Exception>(ReferenceEqualityComparer.Instance);

    internal MailboxPayloadLease(RuntimeMailboxRootOwner owner)
    {
        this.owner = owner;
        Link = new(this);
        RecipientLink = new(this);
        PublicationLink593 = new(this);
    }

    internal MailboxGraphSnapshot? Graph { get; private set; }

    internal void Attach(IDisposable? value)
    {
        backing = value;
        if (value is RuntimeProcessPayloadGroup group) literalRoots801 = group.RetainLiteralRoots801();
        else if (value is MailboxSnapshot snapshot) literalRoots801 = snapshot.RetainLiteralRoots801();
        else if (value is ProcessInfoSnapshot processInfo) literalRoots801 = processInfo.RetainLiteralRoots801();
    }

    internal void AttachSnapshot(IDisposable value, MailboxGraphSnapshot graph)
    {
        backing = value;
        Graph = graph;
    }

    internal void CompleteEmptyCapture()
    {
        ownerReleased = 1;
        references = 0;
        ready = 1;
        queueSettled = 1;
        executing = 1;
        owner.Finished(this);
        Completion.TrySetResult();
    }

    internal bool OwnsPreparedReadOperation807(IDisposable operation)
        => operation is Operation actual && actual.Owns807(this);

    // Protected by an actual operation on this work; graph interests preserve
    // the ancestor work until that same operation is released.
    internal PreparedLoaderLease? FindPreparedGuest807(PreparedLoaderOwner selected)
    {
        if (Volatile.Read(ref backing) is NativeResourceRootSet set
            && set.FindPreparedGuest807(selected) is { } found) return found;
        if (Volatile.Read(ref backing) is PreparedLoaderLease direct
            && direct.Kind807 == PreparedLoaderLeaseKind.Guest && direct.Owns807(selected)) return direct;

        return Graph is { } graph && !ReferenceEquals(graph.RootWork593, this)
            ? graph.RootWork593.FindPreparedGuest807(selected) : null;
    }

    internal IDisposable BorrowOperation()
    {
        var operation = new Operation(this);
        int old = Volatile.Read(ref references);
        while (true)
        {
            if (old <= 0) throw new ObjectDisposedException(nameof(MailboxPayloadLease));
            int next = checked(old + 1);
            int observed = Interlocked.CompareExchange(ref references, next, old);
            if (observed == old)
            {
                return operation;
            }
            old = observed;
        }
    }

    internal void ReleaseOwner()
    {
        if (Interlocked.Exchange(ref ownerReleased, 1) == 0) Release();
    }

    // An old pending-backing claim or queue conversion may still be copying this token. Until
    // that borrow ends the token slot is as live as the message. New claims see the cleared entry.
    internal void RetireSequenceRoot()
    {
        Interlocked.Exchange(ref retiringSequenceRoot, 1);
        if (Volatile.Read(ref references) == 1 && Volatile.Read(ref ownerReleased) == 0)
            RecipientFragment?.ReleaseSequenceRoot();
    }

    private void Release()
    {
        int count = Interlocked.Decrement(ref references);
        if (count < 0) throw new InvalidOperationException(MailboxCustodyNames.NativeUnderflow);
        if (count == 1 && Volatile.Read(ref retiringSequenceRoot) != 0 && Volatile.Read(ref ownerReleased) == 0)
            RecipientFragment?.ReleaseSequenceRoot();
        if (count != 0) return;
        // A concurrent collector must not retain a consumed recipient copy
        // just because the asynchronous retirement worker has not run yet.
        RecipientFragment?.ReleaseRecipientRoots();
        Volatile.Write(ref ready, 1);
        try
        {
            if (!ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false))
                throw new InvalidOperationException(MailboxCustodyNames.QueueFailed);
        }
        catch (Exception error)
        {
            Interlocked.CompareExchange(ref schedulingFailure, error, null);
            // Still retained by owner's actual active list; final drain retries
            // outside all runtime/mailbox gates and reports this failure.
        }
        finally
        {
            Volatile.Write(ref queueSettled, 1);
        }
        owner.NotifyReady();
        if (SuspensionAckCleanup172) owner.NotifySuspensionAck172();
        RecipientTracker?.NotifyReady();
    }

    public void Execute()
    {
        if (!Ready) return;
        // Queueing never waits for this worker. Settle its success/failure
        // before publishing retirement completion, including drain fallback.
        var spin = new SpinWait();
        while (Volatile.Read(ref queueSettled) == 0) spin.SpinOnce();
        if (Interlocked.CompareExchange(ref executing, 1, 0) != 0) return;
        if (Volatile.Read(ref recipientFragment) is null)
        {
            CompleteLegacyBacking();

            return;
        }
        if (ExecutionContext.IsFlowSuppressed()) _ = CompleteBackingAsync();
        else using (ExecutionContext.SuppressFlow()) _ = CompleteBackingAsync();
    }

    private void CompleteLegacyBacking()
    {
        Exception? retiredFailure = null;
        try
        {
            IDisposable? selected = Interlocked.Exchange(ref backing, null);
            if (selected is IMailboxRootInterest interest)
                MailboxRootSettlement.Settle(interest.ReleaseLast());
            else
                NativeResourceRoots.DisposeGuestGraph593(selected);
        }
        catch (Exception error)
        {
            retiredFailure = error;
        }
        try
        {
            Interlocked.Exchange(ref literalRoots801, null)?.Dispose();
        }
        catch (Exception error)
        {
            retiredFailure = retiredFailure is null ? error : new AggregateException(retiredFailure, error);
        }
        RetirementFailure = retiredFailure;
        Exception? queued = Volatile.Read(ref schedulingFailure);
        Failure = queued ?? retiredFailure;
        if (queued is not null && retiredFailure is not null)
            try
            {
                Failure = new AggregateException(queued, retiredFailure);
            }
            catch (Exception aggregationFailure)
            {
                Failure = aggregationFailure;
            }
        owner.Finished(this);
        if (Failure is null)
        {
            Completion.TrySetResult();
        }
        else
        {
            Completion.TrySetException(Failure);
        }
    }


    private async Task CompleteBackingAsync()
    {
        // Both queued and drain fallback execution avoid the owning actor EC.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        Exception? retiredFailure = null;
        try
        {
            var fragment = Interlocked.Exchange(ref recipientFragment, null);
            if (fragment is not null) await fragment.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            retiredFailure = error;
        }
        try
        {
            IDisposable? selected = Interlocked.Exchange(ref backing, null);
            if (selected is IMailboxRootInterest interest)
                await MailboxRootSettlement.SettleAsync(interest.ReleaseLast()).ConfigureAwait(false);
            else NativeResourceRoots.DisposeGuestGraph593(selected);
        }
        catch (Exception error)
        {
            retiredFailure = retiredFailure is null ? error : new AggregateException(retiredFailure, error);
        }
        try
        {
            Interlocked.Exchange(ref literalRoots801, null)?.Dispose();
        }
        catch (Exception error)
        {
            retiredFailure = retiredFailure is null ? error : new AggregateException(retiredFailure, error);
        }
        RetirementFailure = retiredFailure;
        Exception? queued = Volatile.Read(ref schedulingFailure);
        Failure = queued is null ? retiredFailure : retiredFailure is null ? queued
            : new AggregateException(queued, retiredFailure);
        try
        {
            owner.Finished(this);
        }
        catch (Exception error)
        {
            Failure = Failure is null ? error : new AggregateException(Failure, error);
        }
        if (Failure is null) Completion.TrySetResult();
        else Completion.TrySetException(Failure);
    }

    private sealed class Operation(MailboxPayloadLease value) : IDisposable
    {
        private MailboxPayloadLease? current = value;

        internal bool Owns807(MailboxPayloadLease expected)
            => ReferenceEquals(Volatile.Read(ref current), expected);

        public void Dispose() => Interlocked.Exchange(ref current, null)?.Release();
    }
}
