namespace Erlang;

internal sealed class CodePurgerOperation
{
    internal readonly TaskCompletionSource Settled = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
