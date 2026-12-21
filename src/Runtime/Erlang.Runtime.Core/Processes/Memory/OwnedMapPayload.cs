namespace Erlang;

internal sealed class OwnedMapPayload : IOwnedMapPayload
{
    public IOwnedTermSequence RootPayload { get; }
    public IReadOnlyList<KeyValuePair<Term, Term>> Physical { get; }
    public IReadOnlyList<KeyValuePair<Term, Term>> Canonical { get; }
    public IReadOnlyList<KeyValuePair<Term, Term>> Arithmetic { get; }

    internal OwnedMapPayload(
        ProcessTermSequence root,
        OwnedMapRow[] rows,
        int[] physical,
        int[] canonical,
        int[] arithmetic
    )
    {
        RootPayload = root;
        var owner = (ProcessTermHeap)root.Owner;
        Physical = new OwnedMapEntries(
            owner,
            root,
            rows,
            physical
        );
        Canonical = new OwnedMapEntries(
            owner,
            root,
            rows,
            canonical
        );
        Arithmetic = new OwnedMapEntries(
            owner,
            root,
            rows,
            arithmetic
        );
    }
}
