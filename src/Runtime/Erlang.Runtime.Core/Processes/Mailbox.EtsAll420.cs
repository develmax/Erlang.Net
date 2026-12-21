namespace Erlang;

public sealed partial class Mailbox
{
    internal EtsAdmission PrepareEtsAll420(ProcessContext recipient, Term message)
    {
        if (!ReferenceEquals(recipient.Mailbox, this)) throw new ArgumentException(EtsHeirNames.MailboxAdmission);
        IncomingTerm?.Invoke(message);
        BinarySharingCursor.Pin(message);

        return new(
            this,
            recipient,
            message,
            EtsAllNames.Sender
        );
    }
}
