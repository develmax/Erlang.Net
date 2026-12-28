namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    internal bool OwnsHibernateApplyInputs(Term[] registers)
    {
        if (parent is not { parent: null, previous: null, publicReceiver414: not null } bridge
            || disposed || bridge.disposed || !CanBorrow507 || BindingKind507 != OwnedBindingKind.Opaque
            || !ReferenceEquals(context, bridge.context) || !ReferenceEquals(context.CurrentOwned506, this)
            || !ReferenceEquals(Active, this) || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || registers.Length != Arguments.Length || registers.Length != bridge.Arguments.Length)
            return false;
        for (int i = 0; i < registers.Length; i++)
            if (!ReferenceEquals(registers[i], Arguments[i]) || !ReferenceEquals(registers[i], bridge.Arguments[i])
                || !Frame.KeepsLiveRoot(argumentSlots[i], registers[i])
                || !bridge.Frame.KeepsLiveRoot(bridge.argumentSlots[i], registers[i]))
                return false;

        return true;
    }

    // Called by the admitted BEAM function only after its X registers
    // have been published. Its own dispatch loan is still active here.
    internal void ReleaseHibernateApplyInputs()
    {
        if (parent is not { } bridge || disposed || bridge.disposed ||
            context.CurrentOwned506 is not { } active || active.disposed || !ReferenceEquals(active.parent, this)
            || !ReferenceEquals(Active, active) || !RuntimeActorExecutionTurn.IsOwnedBy(context))
            return;
        foreach (int slot in argumentSlots) Frame.Clear(slot);
        foreach (int slot in bridge.argumentSlots) bridge.Frame.Clear(slot);
    }
}
