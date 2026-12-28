using System.Runtime.ExceptionServices;

namespace Erlang;

public sealed partial class ProcessContext
{
    internal async ValueTask<Term> ReceiveProcessInfoReply601(ReferenceTerm id, bool repeatedFields)
    {
        var matcher = new ProcessInfoReplyMatcher(this, id);
        MailboxSelectionAdmission admission = MailboxSelectionAdmission.ProcessInfoReply601(this, matcher);
        ProcessInfoReplySelection? selected = null;
        Exception? primary = null;
        try
        {
            selected = await ReceiveAdmittedSelecting593(
                value => admission.InvokeProcessInfo601(matcher, value), null, admission);
            Runtime.ThrowIfHalted();
            Cancellation.ThrowIfCancellationRequested();
            if (selected is null) throw new InvalidOperationException(MailboxSnapshotNames.InvalidAdmission);
            // The received origin interest remains held until result publication.
            var captured = new ProcessInfoSnapshot { Value = selected.Tuple.Items[1], RepeatedFields = repeatedFields };

            return captured.CompleteWithLiteral801(Runtime, this, selected.LiteralRoots801);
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
                selected?.Dispose();
            }
            catch (Exception cleanup) when (primary is not null)
            {
                throw new AggregateException(primary, cleanup);
            }
        }
    }

    private sealed class ProcessInfoReplyMatcher(ProcessContext context, ReferenceTerm id)
        : IProcessInfoMailboxSelector<ProcessInfoReplySelection>
    {
        public ProcessContext Context => context;

        public ValueTask<ProcessInfoReplySelection?> Select(Term value)
            => ValueTask.FromResult(value is TupleTerm { Items.Count: 2 } tuple && tuple.Items[0].Equals(id)
                ? new ProcessInfoReplySelection(tuple) : null);
    }

    private sealed class ProcessInfoReplySelection(TupleTerm tuple)
        : IGuestMailboxSelection, IProtocolMailboxSelection
    {
        private IMailboxRootInterest? interest;
        private MailboxGraphSnapshot? graph601;
        private bool attached;
        internal TupleTerm Tuple => tuple;
        internal ModuleLiteralRoots? LiteralRoots801 => graph601?.LiteralRoots801;

        public void AttachSnapshotInterest601(IMailboxRootInterest? value, MailboxGraphSnapshot? graph)
        {
            if (attached) throw new InvalidOperationException(MailboxSnapshotNames.DoubleSelection);
            interest = value;
            graph601 = graph;
            attached = true;
        }

        public void AttachMailboxCandidate(ProcessTermFrame candidate)
            => throw new InvalidOperationException(MailboxSnapshotNames.InvalidAdmission);

        public void Dispose()
        {
            graph601 = null;
            MailboxRootSettlement.Settle(Interlocked.Exchange(ref interest, null)?.ReleaseLast());
        }
    }
}
