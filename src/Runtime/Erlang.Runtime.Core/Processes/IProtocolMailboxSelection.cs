namespace Erlang;

internal interface IProtocolMailboxSelection
{
    void AttachSnapshotInterest601(IMailboxRootInterest? interest, MailboxGraphSnapshot? graph);
}
