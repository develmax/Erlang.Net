namespace Erlang;

internal interface IMessageSendSource
{
    bool HasOwnedRoots { get; }

    Term ExportTerm(Term value);

    PreparedSendArguments PrepareSend(Term target, Term message);
}
