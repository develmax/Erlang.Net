namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private sealed partial class Evacuation
    {
        private int packedIndex = -1;
        private int packedSize;
        private bool deferGrowth;

        internal bool PacksProcessHeap => packedIndex >= 0 && !packsYoung;
        internal bool Resized => packedIndex >= 0 && packedSize != firstYoungSize;

        private int DestinationSize(int index)
            => index == packedIndex ? packedSize : heap.slabs[index].Cells.Length;

        // erl_gc.c major_collection and adjust_after_fullsweep. The mark
        // pass already knows the post-copy occupancy, so a shrink can copy
        // directly into the final class. Foreign addresses, non-term
        // reservations and large, segmented arenas keep their own plan.
        internal bool TryPackProcessHeap(
            Dictionary<ProcessTermSlab, int> indices,
            long liveAndStack,
            ulong requested,
            int continuations
        )
        {
            if (heap.BeamStack is null || heap.MinimumHeapWords > ProcessTermNames.LastFibonacciSlabWords
                || requested > ProcessTermNames.LastFibonacciSlabWords)
                return false;

            int first = -1;
            for (int i = 0; i < heap.slabs.Count; i++)
            {
                var slab = heap.slabs[i];
                if (slab.SourceLocations) continue;
                if (!indices.ContainsKey(slab)) return false;
                if (first < 0 && slab != heap.promotionSpace) first = i;
            }
            if (first < 0) return false;
            ulong reserve = (ulong)(ProcessMemoryLayout.ReservedHeapWords + continuations);
            ulong before = (ulong)(heap.occupiedWords + heap.ManagedStackWords + heap.BeamStackWords) + reserve;
            ulong after = (ulong)liveAndStack + requested + reserve;
            ulong size = Math.Max(heap.MinimumHeapWords, ProcessRuntime.HeapClasses.Next(before));
            if (size == (ulong)heap.YoungCapacityWords && heap.growOnNextSweep)
                size = ProcessRuntime.HeapClasses.Next(size, oneClassLarger: true);
            if (size > ProcessTermNames.LastFibonacciSlabWords) return false;
            firstYoungSize = (int)size;
            if (size < after)
                size = ProcessRuntime.HeapClasses.Next(after);
            else if (3 * size < 4 * after)
                deferGrowth = true;
            else if (4 * after < size)
                size = Math.Max(heap.MinimumHeapWords, ProcessRuntime.HeapClasses.Next(2 * after));

            if (size > ProcessTermNames.LastFibonacciSlabWords)
                return false;
            packedIndex = first;
            packedSize = (int)size;
            reservations[first] = 1;
            for (int i = 0; i < heap.slabs.Count; i++)
            {
                var slab = heap.slabs[i];
                if (slab.SourceLocations || i == first) continue;
                (retired ??= new()).Add(i);
                indices[slab] = first;
            }

            return true;
        }
    }
}
