namespace Erlang;

public sealed partial class ProcessContext
{
    internal ValueTask<T?> ReceiveBeamAdmitted<T>(Func<Term, ValueTask<T?>> select, Term timeout, MailboxSelectionAdmission? receiveAdmission = null) where T : class =>
        ReceiveBeamSelectionAdmitted(
            select,
            timeout,
            rescanRemovedCandidate: false,
            receiveAdmission
        );

    internal ValueTask<T?> ReceiveBeamGuardAdmitted<T>(Func<Term, ValueTask<T?>> select, Term timeout, MailboxSelectionAdmission? receiveAdmission = null) where T : class =>
        ReceiveBeamSelectionAdmitted(
            select,
            timeout,
            rescanRemovedCandidate: true,
            receiveAdmission
        );

    private async ValueTask<T?> ReceiveBeamSelectionAdmitted<T>(
        Func<Term, ValueTask<T?>> select,
        Term timeout,
        bool rescanRemovedCandidate,
        MailboxSelectionAdmission? receiveAdmission
    ) where T : class
    {
        Runtime.ThrowIfHalted();
        try
        {
            T? result = await (rescanRemovedCandidate
                ? Mailbox.ReceiveBeamGuardAdmitted(
                    select,
                    timeout,
                    Cancellation,
                    receiveAdmission
                )
                : Mailbox.ReceiveBeamAdmitted(
                    select,
                    timeout,
                    Cancellation,
                    receiveAdmission
                ));
            try
            {
                Runtime.ThrowIfHalted();
                Cancellation.ThrowIfCancellationRequested();

                return result;
            }
            catch
            {
                if (result is IGuestMailboxSelection abandonedSelection)
                    abandonedSelection.Dispose();
                throw;
            }
        }
        catch (OperationCanceledException) when (Runtime.IsHaltRequested)
        {
            throw new ProcessHaltTransfer(Runtime);
        }
    }
}
