namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // The guest max_heap_size check and the physical copy start with
    // the same full-sweep class, before dead words are reclaimed. The
    // stack includes the saved return addresses as well as the Y slots.
    internal ulong FullSweepDestination(ulong allocated, int continuations)
    {
        lock (Gate)
        {
            ulong before = allocated + (ulong)(ManagedStackWords + BeamStackWords + continuations + ProcessMemoryLayout.ReservedHeapWords);
            ulong size = Math.Max(MinimumHeapWords, ProcessRuntime.HeapClasses.Next(before));

            return growOnNextSweep && size == (ulong)YoungCapacityWords
                ? ProcessRuntime.HeapClasses.Next(size, oneClassLarger: true) : size;
        }
    }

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
            int continuations,
            bool hibernate,
            bool keepFrames
        )
        {
            if (!hibernate && (heap.BeamStack is null || heap.MinimumHeapWords > ProcessTermNames.LastFibonacciSlabWords
                || requested > ProcessTermNames.LastFibonacciSlabWords))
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
            if (hibernate)
            {
                // erl_gc.c garbage_collect_hibernate includes the entire
                // retained stack. Managed frames and Y slots are already
                // charged in liveAndStack. BEAM return addresses are separate.
                // Only hibernate/0 may keep those frames here. Its caller
                // already owns the saved return address. hibernate/3 must
                // create a fresh continuation after discarding the stack.
                int sleepReserve = keepFrames && (heap.ManagedStackWords != 0 || continuations != 0)
                    ? ProcessMemoryLayout.ReservedHeapWords : HibernateReserve;
                if ((!keepFrames && (heap.ManagedStackWords != 0 || heap.BeamStackWords != 0 || continuations != 0))
                    || continuations < 0 || liveAndStack + continuations > ProcessTermNames.LastFibonacciSlabWords - sleepReserve)
                    return false;
                firstYoungSize = checked((int)liveAndStack + continuations + sleepReserve);

                return PackInto(indices, first, firstYoungSize);
            }
            ulong reserve = (ulong)(ProcessMemoryLayout.ReservedHeapWords + continuations);
            ulong after = (ulong)liveAndStack + requested + reserve;
            ulong size = heap.FullSweepDestination((ulong)heap.occupiedWords, continuations);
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

            return PackInto(indices, first, (int)size);
        }

        private bool PackInto(Dictionary<ProcessTermSlab, int> indices, int first, int size)
        {
            packedIndex = first;
            packedSize = size;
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
