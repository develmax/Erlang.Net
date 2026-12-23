namespace Erlang;

internal sealed partial class BeamOwnedRoots
{
    internal MailboxSelectionAdmission? ReceiveAdmission()
    {
        RequireOpen();

        return MailboxSelectionAdmission.Beam(context, frame);
    }

    internal PreparedSendArguments PrepareSend(Term target, Term message)
    {
        RequireOpen();

        return ErlangOperatorValues.PrepareInternalSend(
            context,
            frame,
            target,
            message
        );
    }
}
