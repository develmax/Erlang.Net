namespace Erlang;

internal sealed partial class BeamOwnedRoots
{
    internal MailboxSelectionAdmission? ReceiveAdmission593()
    {
        RequireOpen553();

        return MailboxSelectionAdmission.Beam(context, frame);
    }

    internal PreparedSendArguments PrepareSend593(Term target, Term message)
    {
        RequireOpen553();

        return ErlangOperatorValues.PrepareInternalSend593(
            context,
            frame,
            target,
            message
        );
    }
}
