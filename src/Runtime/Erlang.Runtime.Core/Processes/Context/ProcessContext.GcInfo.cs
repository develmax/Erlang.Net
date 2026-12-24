namespace Erlang;

public sealed partial class ProcessContext
{
    internal ProcessHeapLimit MaximumHeap { get; set; } = ProcessHeapLimit.Default;

    // Only BeamLocalFrame allocates from OwnedWords504. Slabs and
    // mailbox fragments have separate backing, so count each arena once.
    internal (long Heap, long Stack, long Total) PhysicalMemory()
    {
        long stack = OwnedWords504.Snapshot.ReservedWords;
        long heap = (termHeap506?.CapacityWords ?? 0) + stack;

        return (heap, stack, heap + Mailbox.FragmentCapacityWords());
    }

    internal bool HeapWarningSent { get; set; }
    internal ulong SharedBinaryWords => termHeap506?.SharedBinaryWords() ?? 0;

    internal Term ChangeMaximumHeap(Term value)
    {
        var next = ProcessHeapLimit.Parse(value);
        if (next.Size != 0 && next.Size < HeapPolicy.MinimumHeapWords)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var previous = MaximumHeap;
        MaximumHeap = next.Resolve(Runtime.MaximumHeapDefault);
        HeapWarningSent = false;

        return previous.ToTerm();
    }

    internal Term CollectionInfo()
    {
        var policy = GarbageCollectionPolicy.Snapshot;

        return Term.List(
            Term.Tuple(Term.A(ProcessSpawnResourceNames.MaximumHeap), MaximumHeap.ToTerm()),
            Term.Tuple(Term.A(ResourcePolicyNames.MinimumBinaryHeap), new Integer(HeapPolicy.MinimumBinaryHeapWords)),
            Term.Tuple(Term.A(ResourcePolicyNames.MinimumHeap), new Integer(HeapPolicy.MinimumHeapWords)),
            Term.Tuple(Term.A(ProcessFullSweepNames.Flag), Term.I(policy.Threshold)),
            Term.Tuple(Term.A(ResourcePolicyNames.MinorCollections), Term.I(policy.MinorCollections))
        );
    }
}
