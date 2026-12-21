namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    internal static ResourceReferenceTerm AdmitRehydratedPrepared807(
        ResourceReferenceTerm reference,
        PreparedLoaderOwner owner,
        AtomicsHostCopyTransaction? transaction = null
    )
    {
        var invocation = Active;
        if (invocation is { IsDisposed: false, CanBorrow507: true } && invocation.BindingKind507 != OwnedBindingKind.Opaque
            && ReferenceEquals(invocation.Runtime, owner.Runtime807) && ReferenceEquals(invocation.context.CurrentOwned506, invocation)
            && RuntimeActorExecutionTurn.IsOwnedBy(invocation.context))
            return (ResourceReferenceTerm)invocation.Frame.AdoptGuestInto507(invocation.Frame.Reserve(), reference);

        return PreparedLoaderRoots.HostCopy807(reference, transaction);
    }
}
