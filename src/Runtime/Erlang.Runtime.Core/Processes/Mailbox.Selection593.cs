namespace Erlang;

public sealed partial class Mailbox
{
    internal async ValueTask<T?> ReceiveGuestSelecting593<T>(
        Func<Term, ValueTask<T?>> select,
        Term? timeout,
        CancellationToken cancellation,
        MailboxSelectionAdmission? admission
    ) where T : class
    {
        try
        {
            TimeSpan? initial = timeout is Integer integer && integer.Value.IsZero ? TimeSpan.Zero : null;

            return await ReceiveCore593(
                select,
                initial,
                cancellation,
                timeout is null ? null : () => ReceiveTimeoutValue.Parse(timeout),
                receiveAdmission: admission
            );
        }
        finally
        {
            WaitingStateChanged?.Invoke(false);
        }
    }
}
