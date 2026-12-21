namespace Erlang;

public sealed partial class ProcessContext
{
    internal ResourceReferenceTerm AdmitRegexProducer597(ResourceReferenceTerm reference, ReMagicBacking backing)
    {
        if (!ReferenceEquals(backing.Runtime597, Runtime)) throw new InvalidOperationException(ReMagicNames.Invalid);
        var invocation = CurrentOwned506;
        if (invocation is { IsDisposed: false, CanBorrow507: true, BindingKind507: OwnedBindingKind.RuntimeRead535 }
            && ReferenceEquals(invocation, OwnedTermInvocation.Active) && invocation.OwnsContext507(this)
            && RuntimeActorExecutionTurn.IsOwnedBy(this))
            return (ResourceReferenceTerm)invocation.Frame.AdoptGuestInto507(invocation.Frame.Reserve(), reference);

        return ReMagicRoots.HostCopy597(reference);
    }

    internal void RequireRegexReference597(ReferenceTerm reference, ReMagicBacking backing)
    {
        if (!ReferenceEquals(backing.Runtime597, Runtime) || reference is not ResourceReferenceTerm resource
            || !ReferenceEquals(ReMagicRoots.Direct597(resource, Runtime), backing)
            || (resource.OwnedStorage562 is null && resource.RegexHost597?.Owns(backing) != true))
            throw new ErlangException(ErlangErrorReasons.BadArgument);
    }
}
