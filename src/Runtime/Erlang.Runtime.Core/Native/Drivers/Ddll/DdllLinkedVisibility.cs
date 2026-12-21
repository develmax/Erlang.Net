namespace Erlang;

internal sealed class DdllLinkedVisibility
{
    internal DdllLinkedVisibility(DdllParentRow owner, ErlDriverLinkedScope scope)
    {
        Owner = owner;
        Scope = scope;
    }

    internal DdllParentRow Owner { get; }
    internal ErlDriverLinkedScope Scope { get; }
    internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
