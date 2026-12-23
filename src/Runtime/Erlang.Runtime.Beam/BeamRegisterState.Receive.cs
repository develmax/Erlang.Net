namespace Erlang;

internal sealed partial class BeamRegisterState
{
    internal MailboxSelectionAdmission? ReceiveAdmission() => ownedRoots?.ReceiveAdmission();

    public PreparedSendArguments PrepareSend(Term target, Term message)
        => ownedRoots?.PrepareSend(target, message) ?? new(target, message);
}
