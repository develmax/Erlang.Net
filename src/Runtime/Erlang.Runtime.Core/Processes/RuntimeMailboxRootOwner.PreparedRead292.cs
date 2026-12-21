namespace Erlang;

internal sealed partial class RuntimeMailboxRootOwner
{
    internal void RequirePreparedReadWork292(ProcessRuntime runtime, MailboxPayloadLease work)
    {
        lock (gate)
        {
            if (!ReferenceEquals(runtime.MailboxRoots593, this) || !ReferenceEquals(work.Owner593, this))
                throw new NotSupportedException(ProcessTermNames.ForeignRoot);
            ObjectDisposedException.ThrowIf(!work.Registered593 || !work.Published593
                || !ReferenceEquals(work.Link.List, active) || work.Ready || work.Executing, work);
        }
    }
}
