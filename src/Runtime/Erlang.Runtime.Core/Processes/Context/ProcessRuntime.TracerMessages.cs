namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal bool IsLocalTracer(Term state) => state switch
    {
        Pid pid => IsCurrentLocal(pid),
        PortTerm port => port.LocalIdentity is { } owner
            ? ReferenceEquals(owner, LocalIdentity)
            : port.WireIdentity == LocalIdentity.Snapshot,
        _ => false
    };

    internal bool IsLiveTracer(Term state)
    {
        lock (gate)
            return IsLocalTracer(state) && (state is Pid pid ? processes.ContainsKey(pid) : Ports.Alive((PortTerm)state));
    }

    internal async ValueTask SendTracerMessage(Pid target, Term message)
    {
        ProcessContext recipient;
        lock (gate)
        {
            if (!IsCurrentLocal(target) || !processes.TryGetValue(target, out recipient!)) return;
        }

        // enif_send with a null message environment uses a detached fragment
        // even for an on-heap mailbox. Keep publication free of recursive tracing.
        PreparedMailboxMessage prepared;
        try
        {
            prepared = await mailboxRoots593.PrepareMailboxMessageAsync(
                this,
                recipient,
                ProcessMessageQueueDataMode.OffHeap,
                message
            ).ConfigureAwait(false);
        }
        catch (ObjectDisposedException) when (!IsLiveTracer(target))
        {
            return;
        }
        await using var lifetime = prepared.ConfigureAwait(false);
        using var publication = MailboxPublicationScope.Forward(this, prepared.Graph);
        lock (gate)
        {
            if (!processes.TryGetValue(target, out var current) || !ReferenceEquals(current, recipient)) return;
            recipient.Mailbox.SendTracedSnapshot593(
                prepared.Value,
                null,
                preserve: true,
                traceAdmission: false,
                publication593: publication
            );
        }
    }
}
