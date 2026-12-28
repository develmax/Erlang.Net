namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private ulong youngBinaryLimit = ResourcePolicyNames.InitialBinaryHeapWords;
    private ulong oldBinaryLimit = ResourcePolicyNames.InitialBinaryHeapWords;
    private ulong retainedYoungBinaryWords;
    private ulong retainedOldBinaryWords;

    private ulong YoungBinaryWords => retainedYoungBinaryWords + BinaryPressureWords;
    internal bool OldBinaryHeapFull => retainedOldBinaryWords >= oldBinaryLimit;

    // Writable BinRefs and external identifiers also use this header table.
    private bool HasOffHeapHeaders()
        => YoungBinaryWords != 0 || retainedOldBinaryWords != 0 ||
            magicAddresses576.Values.Any(static header => header.Published);

    // A full sweep resizes the old virtual heap from the young pressure
    // before sweeping. Minor promotion changes occupancy but not that limit.
    // Called under Gate after the off-heap lists and old block set commit.
    private void UpdateBinaryGenerations(bool major)
    {
        if (major) oldBinaryLimit = NextBinaryLimit(YoungBinaryWords, oldBinaryLimit);
        ulong young = 0;
        ulong old = 0;
        foreach (var node in magicAddresses576.Values)
        {
            if (!node.Published) continue;
            ulong words = (ulong)node.PressureWords;
            if (oldBlocks508.Contains(node.Block.Identity)) old += words;
            else young += words;
        }
        retainedYoungBinaryWords = young;
        retainedOldBinaryWords = old;
        youngBinaryLimit = NextBinaryLimit(young, youngBinaryLimit);
        binaryPressureWords = 0;
    }

    private ulong NextBinaryLimit(ulong used, ulong previous)
    {
        ulong size = previous;
        if (used < size / 4) return Math.Max(MinimumBinaryHeapWords, size / 2);
        // Preserve the integer divisions at the growth boundary.
        while (used / 3 > size / 4)
        {
            ulong next = (ulong)(size * 1.618);
            if (next <= size) break;
            size = next;
        }

        return Math.Max(MinimumBinaryHeapWords, size);
    }
}
