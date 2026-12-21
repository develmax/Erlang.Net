namespace Erlang;

internal sealed class MailboxGuestCandidate : IDisposable
{
    private ProcessTermFrame? frame;
    private IMailboxRootInterest? protocolInterest601;
    private MailboxGraphSnapshot? protocolGraph601;
    private bool protocol601;
    internal Term Value { get; }

    internal MailboxGuestCandidate(Term value, MailboxGraphSnapshot? graph)
    {
        protocolInterest601 = (IMailboxRootInterest?)graph?.Retain();
        protocolGraph601 = graph; // Metadata borrowed under the exact retained interest.
        protocol601 = true;
        Value = value;
    }

    internal MailboxGuestCandidate(ProcessContext context, Term value) : this(context, value, null) { }

    internal MailboxGuestCandidate(ProcessContext context, Term value, MailboxGraphSnapshot? graph)
    {
        frame = context.TermHeap506.Enter();
        try
        {
            Value = MailboxValueEscape.ImportGuestWithLiteral801(
                context.Runtime,
                frame,
                value,
                graph?.LiteralRoots801
            );
        }
        catch (Exception original)
        {
            try
            {
                Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }

    internal void AttachTo(object? selected)
    {
        if (selected is null)
            return;
        if (protocol601)
        {
            if (selected is not IProtocolMailboxSelection protocol)
                throw new InvalidOperationException(MailboxSnapshotNames.InvalidAdmission);
            protocol.AttachSnapshotInterest601(protocolInterest601, protocolGraph601);
            protocolInterest601 = null;
            protocolGraph601 = null;

            return;
        }
        if (selected is not IGuestMailboxSelection owned)
            throw new InvalidOperationException(MailboxCustodyNames.InvalidReceiveSelection);

        owned.AttachMailboxCandidate593(frame ?? throw new ObjectDisposedException(nameof(MailboxGuestCandidate)));
        frame = null;
    }

    public void Dispose()
    {
        Exception? first = null, second = null;
        try
        {
            Interlocked.Exchange(ref frame, null)?.Dispose();
        }
        catch (Exception error)
        {
            first = error;
        }
        try
        {
            protocolGraph601 = null;
            MailboxRootSettlement.Settle(Interlocked.Exchange(ref protocolInterest601, null)?.ReleaseLast());
        }
        catch (Exception error)
        {
            second = error;
        }
        if (first is not null && second is not null) throw new AggregateException(first, second);
        if (first is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
        if (second is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(second).Throw();
    }
}
