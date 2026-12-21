namespace Erlang;

internal sealed partial class BeamRegisterState
{
    internal MailboxSelectionAdmission? ReceiveAdmission593() => roots507?.ReceiveAdmission593();

    internal PreparedSendArguments PrepareSend593(Term target, Term message)
        => roots507?.PrepareSend593(target, message) ?? new(target, message);
}
