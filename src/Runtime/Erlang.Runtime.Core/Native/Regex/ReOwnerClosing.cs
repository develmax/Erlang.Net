namespace Erlang;

internal sealed class ReOwnerClosing(ProcessRuntime owner) : OperationCanceledException
{
    internal ProcessRuntime Owner { get; } = owner;
}
