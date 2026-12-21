namespace Erlang;

public sealed partial class ProcessContext
{
    internal ResourceReferenceTerm AdmitAtomicsProducer586(ResourceReferenceTerm reference, AtomicsGuestRoot backing)
    {
        if (!ReferenceEquals(backing.Runtime586, Runtime) || !ReferenceEquals(backing.Owner, Runtime.AtomicsOwner413))
            throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
        var invocation = CurrentOwned506;
        if (invocation is { IsDisposed: false, CanBorrow507: true, BindingKind507: OwnedBindingKind.RuntimeRead535 }
            && ReferenceEquals(invocation, OwnedTermInvocation.Active)
            && invocation.OwnsContext507(this)
            && RuntimeActorExecutionTurn.IsOwnedBy(this))
            return (ResourceReferenceTerm)invocation.Frame.AdoptGuestInto507(invocation.Frame.Reserve(), reference);

        return AtomicsRoots.HostCopy586(reference);
    }

    internal void RequireAtomicsReference586(ReferenceTerm reference, AtomicsGuestRoot backing)
    {
        if (!ReferenceEquals(backing.Runtime586, Runtime) || !ReferenceEquals(backing.Owner, Runtime.AtomicsOwner413)
            || reference is not ResourceReferenceTerm resource
            || !ReferenceEquals(AtomicsRoots.Direct586(resource, Runtime), backing))
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (resource.OwnedStorage562 is not null || resource.AtomicsHost586?.Owns586(backing) == true)
            return;

        throw new ErlangException(ErlangErrorReasons.BadArgument);
    }
}
