namespace Erlang;

internal interface IMessageSendSource
{
    bool HasOwnedRoots507 { get; }

    Term Export507(Term value);

    PreparedSendArguments PrepareSend593(Term target, Term message);
}
