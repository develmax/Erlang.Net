namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // AllocateEncoded526 holds Gate through capture and publication. Avoid
    // the synthetic tuple and walker only when both edges independently
    // have the same empty-capture proof used by Capture801. The proof
    // concerns literal ownership only. GC must still trace both edges.
    private bool HasEmptyPairCapture(Term[] children)
        => children.Length == 2 && LiteralDomain800 is null
            && HasEmptyPairEdge(children[0]) && HasEmptyPairEdge(children[1]);

    private bool HasEmptyPairEdge(Term child)
    {
        if (ImmediateTermRoot.IsEmpty(child)) return true;

        // Fall back even for stale local blocks. The full walk owns error
        // ordering, all foreign checks and all arena and intrinsic leases.
        return child is Cons or TupleTerm
            && Storage(child) is ProcessTermSequence { HasEmptyLiteralCapture200: true } block
            && ReferenceEquals(block.Owner, this)
            && blocks.TryGetValue(block.Identity, out var active) && ReferenceEquals(active, block)
            && CanUseImmutableClosure293(child, block);
    }
}
