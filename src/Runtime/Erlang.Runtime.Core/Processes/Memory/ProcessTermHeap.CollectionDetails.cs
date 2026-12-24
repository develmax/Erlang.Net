namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal (long Capacity, ProcessTermAllocationSnapshot Occupied,
        ulong Young, ulong YoungLimit, ulong Old, ulong OldLimit) CollectionSnapshot()
    {
        lock (Gate)
            return (CapacityWords, AllocationSnapshot567, YoungBinaryWords,
                Math.Max(youngBinaryLimit, MinimumBinaryHeapWords), retainedOldBinaryWords,
                Math.Max(oldBinaryLimit, MinimumBinaryHeapWords));
    }
}
