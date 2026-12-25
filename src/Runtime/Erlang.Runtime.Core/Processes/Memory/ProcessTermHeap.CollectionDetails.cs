namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal (long Capacity, ProcessTermAllocationSnapshot Occupied,
        ulong Young, ulong YoungLimit, ulong Old, ulong OldLimit) CollectionSnapshot(bool excludeLocations = false)
    {
        lock (Gate)
            return (CapacityWords, AllocationSnapshot(excludeLocations), YoungBinaryWords,
                Math.Max(youngBinaryLimit, MinimumBinaryHeapWords), retainedOldBinaryWords,
                Math.Max(oldBinaryLimit, MinimumBinaryHeapWords));
    }
}
