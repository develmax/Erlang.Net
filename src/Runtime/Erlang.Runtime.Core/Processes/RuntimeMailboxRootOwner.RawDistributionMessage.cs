namespace Erlang;

internal sealed partial class RuntimeMailboxRootOwner
{
    internal async ValueTask<PreparedRawDistributionMailboxMessage> PrepareRawDistributionMailboxMessageAsync(
        ProcessRuntime runtime,
        ProcessContext recipient,
        ProcessMessageQueueDataMode mode,
        Term source,
        Term rawToken,
        ModuleLiteralRoots? carriedLiteral801 = null,
        MailboxPendingBackingClaim? retainedSource = null
    )
    {
        runtime.AssertSequenceTracePreparation();
        var work = new MailboxPayloadLease(this);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            active.AddLast(work.Link);
            work.MarkRegistered593();
        }
        try
        {
            // Wrapper exists only for portable/native preparation. Actual
            // import uses TWO root slots, never wrapper tuple heap words.
            using ProcessTermBorrow? sourceBorrow = retainedSource?.BorrowPreparationSource(
                runtime,
                source,
                retainedSource.Original.TraceToken,
                rawToken
            );
            Term complete = Term.Tuple(source, rawToken);
            ProcessContext? literalActor = RuntimeActorExecutionTurn.CurrentLiteralContext801(runtime);
            ModuleLiteralRoots? literalRoots = sourceBorrow is not null
                ? ModuleLiteralRoots.Capture801(sourceBorrow.Owner, complete, carriedLiteral801)
                : literalActor is null ? carriedLiteral801?.Retain801()
                : ModuleLiteralRoots.Capture801(literalActor.TermHeap506, complete, carriedLiteral801);
            work.AttachLiteralRoots801(literalRoots);
            work.Attach(NativeResourceRoots.RetainGraph524(complete, runtime));
            var portable = (TupleTerm)OwnedTermDetachedCopy.CopyGuestLiteral801(runtime, complete, literalRoots);
            Term message = portable.Items[0], raw = portable.Items[1];
            MailboxMessageFragment fragment = await MailboxMessageFragment.CreatePreparedRawDistributionAsync(
                runtime,
                mode == ProcessMessageQueueDataMode.OnHeap ? recipient : null,
                message,
                raw,
                literalRoots
            ).ConfigureAwait(false);
            work.AttachRecipientPreparation(fragment, recipient.Mailbox.PayloadRetirements593);
            var graph = new MailboxGraphSnapshot(runtime, work, message);
            lock (gate) ObjectDisposedException.ThrowIf(closed, this);

            return new(new(graph, fragment.Value, fragment.Token), raw);
        }
        catch (Exception primary)
        {
            work.ReleaseOwner();
            try
            {
                await MailboxRootSettlement.SettleAsync(work).ConfigureAwait(false);
            }
            catch (Exception cleanup) when (!ReferenceEquals(primary, cleanup))
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }
}
