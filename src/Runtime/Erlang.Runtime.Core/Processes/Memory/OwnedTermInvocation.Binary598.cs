namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    internal static ResourceReferenceTerm AdmitRehydratedBinary598(ResourceReferenceTerm reference, BinaryProgramBacking backing,
        AtomicsHostCopyTransaction? transaction = null)
    {
        var invocation = Active;
        if (invocation is { IsDisposed: false, CanBorrow507: true } && invocation.BindingKind507 != OwnedBindingKind.Opaque
            && ReferenceEquals(invocation.Runtime, backing.Runtime598) && ReferenceEquals(invocation.context.CurrentOwned506, invocation)
            && RuntimeActorExecutionTurn.IsOwnedBy(invocation.context))
            return (ResourceReferenceTerm)invocation.Frame.AdoptGuestInto507(invocation.Frame.Reserve(), reference);

        return BinaryProgramRoots.HostCopy598(reference, transaction);
    }
}
