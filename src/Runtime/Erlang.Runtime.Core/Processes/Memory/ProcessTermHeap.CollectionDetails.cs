namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal (long Capacity, long PromotionCapacity, long FragmentCapacity, long FragmentSize, ProcessTermAllocationSnapshot Occupied,
        ulong Young, ulong YoungLimit, ulong Old, ulong OldLimit) CollectionSnapshot(bool excludeLocations = false)
    {
        lock (Gate)
            return (CapacityWords, promotionSpace?.Cells.Length ?? 0, fragmentCapacity, FragmentUsedWords, AllocationSnapshot(excludeLocations), YoungBinaryWords,
                youngBinaryLimit, retainedOldBinaryWords, oldBinaryLimit);
    }
}
