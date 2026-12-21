namespace Erlang;

internal sealed partial class RuntimeMailboxRootOwner
{
    // Exact queued-fragment conversion only. The ordinary bare-term producer
    // remains unchanged and still rejects foreign process-heap storage.
    internal async ValueTask<PreparedMailboxMessage> PrepareMailboxMessageFromEntry817Async(
        ProcessRuntime runtime,
        ProcessContext recipient,
        ProcessMessageQueueDataMode mode,
        Term source,
        MailboxEntryCustody custody
    )
    {
        runtime.AssertSequenceTracePreparation();
        if (recipient.Mailbox.DeferredGateHeld || !ReferenceEquals(recipient.Runtime, runtime)
            || !custody.IsRecipient817(recipient.Mailbox.PayloadRetirements593))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        var work = new MailboxPayloadLease(this);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            active.AddLast(work.Link);
            work.MarkRegistered593();
        }
        IDisposable? operation = null;
        ProcessTermBorrow? borrow = null;
        Exception? failure = null;
        try
        {
            operation = custody.BorrowOperation();
            MailboxMessageFragment actual = custody.RecipientFragment
                ?? throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
            if (!ReferenceEquals(actual.Value, source) || !ReferenceEquals(actual.HeapOwner.Runtime524, runtime))
                throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
            borrow = actual.BorrowValueForConversion817(source);
            ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(actual.HeapOwner, source,
                custody.Graph?.LiteralRoots801);
            work.AttachLiteralRoots801(literalRoots);
            // Preserve the existing generic producer's real input backing.
            // This fix does not waive its separately recorded duplicate-anchor debt.
            work.Attach(NativeResourceRoots.RetainGraph524(source, runtime));
            Term portable = OwnedTermDetachedCopy.CopyGuestLiteral801(runtime, source, literalRoots);
            MailboxMessageFragment target = await MailboxMessageFragment.CreatePreparedWithLiteral801Async(
                runtime,
                mode == ProcessMessageQueueDataMode.OnHeap ? recipient : null,
                portable,
                literalRoots
            ).ConfigureAwait(false);
            work.AttachRecipientPreparation(target, recipient.Mailbox.PayloadRetirements593);
            Term observation = MailboxValueEscape.RequiresDetach(source) ? portable : source;
            var graph = new MailboxGraphSnapshot(runtime, work, observation);
            lock (gate) ObjectDisposedException.ThrowIf(closed, this);
            // Input cleanup failure still enters the normal target-work unwind;
            // it cannot strand a successfully constructed unpublished graph.
            ReleaseInput(null);

            return new(graph, target.Value);
        }
        catch (Exception original)
        {
            failure = original;
            work.ReleaseOwner();
            try
            {
                await MailboxRootSettlement.SettleAsync(work).ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                failure = new AggregateException(original, cleanup);
                throw failure;
            }
            throw;
        }
        finally
        {
            // Keep actual source wrappers and native pointers live through
            // complete target preparation AND any failure cleanup.
            ReleaseInput(failure);
        }

        void ReleaseInput(Exception? primary)
        {
            ProcessTermBorrow? heldBorrow = Interlocked.Exchange(ref borrow, null);
            IDisposable? heldOperation = Interlocked.Exchange(ref operation, null);
            MailboxReceiveCleanup.Dispose(
                heldBorrow,
                null,
                heldOperation,
                primary
            );
        }
    }
}
