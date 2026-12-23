namespace Erlang;

public static partial class ErlangOperatorValues
{
    internal static async ValueTask<bool> TrySendCompilerAsync(ProcessContext context, Term target, Term message)
    {
        if (await context.Runtime.TrySendSelfOnHeapMailboxAsync(context, target, message).ConfigureAwait(false))
            return true;
        var source = context.CurrentOwned506;
        if (!context.OwnedExecutionEnabled683 || source is not { IsDisposed: false, CanBorrow507: true }
            || source.BindingKind507 is not (OwnedBindingKind.CompilerGuest or OwnedBindingKind.PreparedGuest)
            || !source.OwnsContext507(context) || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || !context.Runtime.CanBeginMessageSnapshot593(context, target))
            return await TrySendAsync(context, target, message);

        PreparedSendArguments outgoing = PrepareInternalSend(
            context,
            source.Frame,
            target,
            message
        );

        return await TrySendPreparedAsync(context, outgoing).ConfigureAwait(false);
    }

    internal static async ValueTask<bool> TrySendBeamAsync(
        ProcessContext context,
        IMessageSendSource registers,
        Term target,
        Term message
    )
    {
        if (await context.Runtime.TrySendSelfOnHeapMailboxAsync(context, target, message).ConfigureAwait(false))
            return true;
        if (!registers.HasOwnedRoots || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || !context.Runtime.CanBeginMessageSnapshot593(context, target))
            return await TrySendLegacyBeamAsync(
                context,
                registers,
                target,
                message
            );

        PreparedSendArguments outgoing = registers.PrepareSend(target, message);

        return await TrySendPreparedCoreAsync(context, outgoing, registers).ConfigureAwait(false);
    }

    private static ValueTask<bool> TrySendLegacyBeamAsync(
        ProcessContext context,
        IMessageSendSource registers,
        Term target,
        Term message
    )
        => TrySendAsync(context, registers.ExportTerm(target), registers.ExportTerm(message));

    internal static PreparedSendArguments PrepareInternalSend(
        ProcessContext context,
        ProcessTermFrame caller,
        Term target,
        Term message
    )
    {
        var borrowed = context.TermHeap506.Borrow(caller, Term.Tuple(target, message));
        PreparedTermTransfer prepared = context.TermHeap506.PrepareGuestSendBorrow824(borrowed);
        PreparedSendArguments? outgoing = null;
        try
        {
            outgoing = new(prepared);
            outgoing.SetOriginal593(target, message);
            outgoing.AttachPublication593(MailboxPublicationScope.Capture(context.Runtime, prepared.Portable));

            return outgoing;
        }
        catch (Exception original)
        {
            try
            {
                if (outgoing is not null) outgoing.Dispose(); else prepared.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }

    internal static ValueTask<bool> TrySendPreparedAsync(ProcessContext context, PreparedSendArguments outgoing)
        => TrySendPreparedCoreAsync(context, outgoing, null);

    private static async ValueTask<bool> TrySendPreparedCoreAsync(ProcessContext context, PreparedSendArguments outgoing, IMessageSendSource? legacyBeam)
    {
        bool sent;
        Exception? primary = null;
        try
        {
            sent = await context.Runtime.TrySendBackedLocalWithLiteral824Async(
                outgoing.Target,
                outgoing.Message,
                outgoing.Publication593.Graph?.LiteralRoots801,
                context,
                recordSavedCall: true
            ).ConfigureAwait(false);
            if (!sent) sent = context.Runtime.TrySendMessageSnapshot593(context, outgoing);
        }
        catch (Exception error)
        {
            primary = error;
            throw;
        }
        finally
        {
            try
            {
                await outgoing.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup) when (primary is not null)
            {
                throw new AggregateException(primary, cleanup);
            }
        }

        // The final under-R check may observe a changed trace/target policy.
        // No new output happened; use ORIGINAL operands on the old whole path.
        if (sent) return true;

        return legacyBeam is null
            ? await TrySendAsync(context, outgoing.OriginalTarget593, outgoing.OriginalMessage593).ConfigureAwait(false)
            : await TrySendLegacyBeamAsync(
                context,
                legacyBeam,
                outgoing.OriginalTarget593,
                outgoing.OriginalMessage593
            ).ConfigureAwait(false);
    }
}
