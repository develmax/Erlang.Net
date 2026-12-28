namespace Erlang;

public sealed partial class ProcessContext
{
    internal ((long Heap, long Stack, long Total) Memory, Term Details) CollectionDetails(ulong? heapBlocks = null, ulong? oldBlocks = null, bool beamAllocation = false)
    {
        // Slabs can contain both generations. Separate reserved capacity
        // from occupied old words in the shared arena.
        var arena = termHeap506;
        var snapshot = arena?.CollectionSnapshot(excludeLocations: true) ?? default;
        long stack = OwnedWords504.Snapshot.ReservedWords;
        // OTP 29.2.1 x64 reports a two-word temporary frame during an
        // allocation slow path. It is gone by the next process_info call.
        long reportedStack = StackWords(stack) + (beamAllocation ? 2 : 0);
        long fragments = Mailbox.FragmentCapacityWords();
        long heap = snapshot.Capacity;
        long old = snapshot.Occupied.OldAllocationWords;
        long recent = snapshot.Occupied.SurvivorAllocationWords;
        long oldCapacity = Math.Max(old, Math.Min(snapshot.PromotionCapacity,
            snapshot.Capacity - recent - snapshot.Occupied.NurseryAllocationWords));
        ulong initial = initialHeapPolicy.MinimumBinaryHeapWords;

        static Term Item(string name, System.Numerics.BigInteger value)
            => Term.Tuple(Term.A(name), new Integer(value));

        return ((heap - oldCapacity - snapshot.FragmentCapacity, stack, heap + fragments), Term.List(
            Item("old_heap_block_size", oldBlocks ?? (ulong)oldCapacity),
            Item("heap_block_size", heapBlocks ?? (ulong)(heap - oldCapacity - snapshot.FragmentCapacity)),
            Item("mbuf_size", fragments + snapshot.FragmentSize),
            Item("recent_size", recent),
            Item(ProcessInfoResourceNames.StackSize, WaitingForHibernateTransfer ? 1 : reportedStack),
            Item("old_heap_size", old),
            Item(
                ProcessInfoResourceNames.HeapSize,
                recent + snapshot.Occupied.NurseryAllocationWords - snapshot.FragmentSize +
                (heapBlocks.HasValue ? (long)SpawnArgumentWords : 0)
            ),
            Item("bin_vheap_size", snapshot.Young),
            Item("bin_vheap_block_size", arena is null ? initial : snapshot.YoungLimit),
            Item("bin_old_vheap_size", snapshot.Old),
            Item("bin_old_vheap_block_size", arena is null ? initial : snapshot.OldLimit)
        ));
    }
}
