namespace Erlang;

internal sealed class ReInvocation
{
    internal int Count;
    internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
