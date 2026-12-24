namespace Erlang;

public sealed partial class ProcessContext
{
    internal UnlimitedHeapPolicy MaximumHeap { get; set; } = UnlimitedHeapPolicy.Default;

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
