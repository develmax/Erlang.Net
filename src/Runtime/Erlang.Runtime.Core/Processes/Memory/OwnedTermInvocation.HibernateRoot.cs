namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    // A VM process root has no parent, so the regular result path exports
    // fresh tuple scaffolding. Preserve its authenticated literal children
    // through guest hibernate transfers until payload641 takes its own lease.
    private bool EntersVmHibernateRoot()
        => CanBorrow507 && !disposed && context.VmSourceRoot641
            && ReferenceEquals(Active, this) && ReferenceEquals(context.CurrentOwned506, this)
            && RuntimeActorExecutionTurn.IsOwnedBy(context)
            && parent is { parent: null, previous: null, publicReceiver414: null, disposed: false, trampoline: false } root
            && ReferenceEquals(previous, root) && ReferenceEquals(root.context, context);

    private Term HoldVmHibernateControl(Term tuple)
    {
        using var literals = ModuleLiteralRoots.Capture801(context.TermHeap506, tuple);
        if (literals is null)
            return parent!.HoldControl506(tuple);

        return parent!.Frame.SetLocalGraph507(parent.controlSlot, tuple);
    }
}
