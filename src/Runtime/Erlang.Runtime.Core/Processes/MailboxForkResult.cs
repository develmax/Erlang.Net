using System.Runtime.ExceptionServices;

namespace Erlang;

// Trusted runtime publication must retain this outcome until its outside-lock
// finally. Never discard a rejected token or inspect Failure and throw inside R.
internal readonly struct MailboxForkResult(
    MailboxPayloadLease? admitted,
    MailboxPayloadLease? rejected,
    Exception? failure
)
{
    internal MailboxPayloadLease? Admitted { get; } = admitted;
    internal MailboxPayloadLease? Rejected { get; } = rejected;
    internal Exception? Failure { get; } = failure;

    internal async ValueTask<MailboxPayloadLease?> ResolveOutsideMonitors()
    {
        Exception? cleanup = null;
        try
        {
            await MailboxRootSettlement.SettleAsync(Rejected).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            cleanup = error;
        }

        if (Failure is not null && cleanup is not null)
            throw new AggregateException(Failure, cleanup);

        if (Failure is not null)
            ExceptionDispatchInfo.Capture(Failure).Throw();

        if (cleanup is not null)
            ExceptionDispatchInfo.Capture(cleanup).Throw();

        return Admitted;
    }
}
