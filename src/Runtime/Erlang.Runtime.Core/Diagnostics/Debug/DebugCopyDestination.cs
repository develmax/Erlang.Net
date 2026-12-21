namespace Erlang;

// Only the authenticated copy body creates this destination. Publish completed
// children in its actual registered invocation frame before binding parents or
// canonical function environments. Existing copy traversals decide sharing;
// this destination never memoizes distinct source occurrences.
internal sealed class DebugCopyDestination
{
    private readonly OwnedTermInvocation invocation;
    private readonly HashSet<Term> published = new(ReferenceEqualityComparer.Instance);

    internal DebugCopyDestination(ProcessContext context, OwnedTermInvocation invocation)
    {
        if (!ReferenceEquals(context.CurrentOwned506, invocation) || invocation.IsDisposed
            || invocation.BindingKind507 != OwnedBindingKind.LocalDebugCopy377
            || !invocation.CanBorrow507 || !invocation.OwnsContext507(context)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context))
            throw new InvalidOperationException(OwnedBoundaryNames.PublicationChanged);
        this.invocation = invocation;
    }

    internal Term Adopt(Term value)
    {
        if (published.Contains(value)) return value;
        Term owned = invocation.Frame.AdoptGuestInto507(invocation.Frame.Reserve(), value);
        published.Add(owned);

        return owned;
    }
}
