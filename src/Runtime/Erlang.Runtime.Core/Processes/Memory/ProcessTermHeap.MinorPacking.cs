namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private sealed partial class Evacuation
    {
        private bool packsYoung;
        private ulong youngReserve;
        private int firstYoungSize;

        // OTP 29.2.1 erl_gc.c minor_collection. The live part of each
        // fragment joins a single young destination. Keep the old slab,
        // borrowed addresses, metadata and non-term reservations distinct.
        internal void PlanYoung(
            Dictionary<ProcessTermSlab, int> indices,
            ulong requested,
            int continuations)
        {
            if (heap.BeamStack is null || promotionWords == 0
                || heap.MinimumHeapWords > ProcessTermNames.LastFibonacciSlabWords
                || requested > ProcessTermNames.LastFibonacciSlabWords)
                return;

            int first = -1;
            for (int i = 0; i < heap.slabs.Count; i++)
            {
                var slab = heap.slabs[i];
                if (slab.SourceLocations || slab == heap.promotionSpace) continue;
                if (!indices.ContainsKey(slab)) return;
                if (first < 0 && !slab.BifFragment) first = i;
            }
            if (first < 0) return;

            ulong before = (ulong)(heap.occupiedWords - heap.PromotedWords);
            ulong stack = (ulong)(heap.ManagedStackWords + heap.BeamStackWords + continuations);
            ulong need = requested + ProcessMemoryLayout.ReservedHeapWords;
            ulong size = Math.Max(heap.MinimumHeapWords, ProcessRuntime.HeapClasses.Next(stack + Math.Max(before, need)));
            if (size > ProcessTermNames.LastFibonacciSlabWords) return;

            packedIndex = first;
            firstYoungSize = packedSize = (int)size;
            youngReserve = stack + need;
            packsYoung = true;
            reservations[first] = 1;
            for (int i = 0; i < heap.slabs.Count; i++)
            {
                var slab = heap.slabs[i];
                if (slab.SourceLocations || slab == heap.promotionSpace || i == first) continue;
                (retired ??= new()).Add(i);
                indices[slab] = first;
            }
        }

        // The root pass knows how many words will promote. Allocate the
        // final class directly but charge the larger peak when shrinking.
        private void AdjustYoung()
        {
            ulong needed = (ulong)Used(packedIndex) + youngReserve;
            ulong size = (ulong)packedSize;
            ulong old = (ulong)promotionWords;
            if (size > ProcessMemoryLayout.MinorShrinkThreshold && 4 * needed < size &&
                (size > ProcessMemoryLayout.LargeHeapThreshold || size > old))
            {
                ulong wanted = 3 * needed;
                if (9 * wanted < old) wanted = Math.Max(wanted, old / 8);
                size = Math.Min(size, Math.Max(heap.MinimumHeapWords, ProcessRuntime.HeapClasses.Next(wanted)));
            }
            else if (needed > size)
                size = ProcessRuntime.HeapClasses.Next(needed);

            if (size <= ProcessTermNames.LastFibonacciSlabWords)
                packedSize = (int)size;
        }
    }
}
