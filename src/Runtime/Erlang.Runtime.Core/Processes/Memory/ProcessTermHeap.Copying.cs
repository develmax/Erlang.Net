namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private bool CanCopy(bool major, int deadCount, ulong nextOld, ulong arenaLimit)
    {
        ulong capacity = (ulong)CapacityWords;
        if (arenaLimit != ulong.MaxValue)
        {
            // Every source slab can have at most one equal-sized destination.
            // Reserve space for a new old generation before any native allocation.
            ulong extra = !major && promotionSpace is null ? nextOld : 0;
            if (capacity > arenaLimit / 2 || extra > arenaLimit - 2 * capacity)
                return false;
        }
        if (!major || deadCount != 0 || promotionSpace is not null) return true;
        // No holes and no dead cells: another copy cannot compact this heap.
        foreach (var slab in slabs)
            if (!slab.Packed || slab.FreeWords > slab.Cells.Length / 5) return true;
        return false;
    }

    // Each live allocation appears exactly once in blocks even if it has
    // multiple parents, dictionary entries, mailbox roots or borrowed views.
    // Keep external addresses and non-term reservations (hibernate) stable.
    private Evacuation? PrepareEvacuation(bool major, HashSet<long> marked, ulong nextOld)
    {
        if (marked.Count == 0 || closing) return null;
        var plan = new Evacuation(this, marked.Count);
        try
        {
            var occupied = new Dictionary<ProcessTermSlab, long>();
            var fixedSlabs = new HashSet<ProcessTermSlab>();
            foreach (var frame in frames)
                if (frame.BorrowedBlock is { } borrowed && ReferenceEquals(borrowed.Owner, this))
                    fixedSlabs.Add(borrowed.Slab);
            foreach (var block in blocks.Values)
            {
                var slab = block.Slab;
                occupied[slab] = occupied.GetValueOrDefault(slab) + block.AllocationWords526;
                if (block.AddressPublished || (!major && oldBlocks508.Contains(block.Identity)))
                    fixedSlabs.Add(slab);
            }

            var indices = new Dictionary<ProcessTermSlab, int>();
            for (int i = 0; i < slabs.Count; i++)
            {
                var slab = slabs[i];
                if (!fixedSlabs.Contains(slab) && occupied.GetValueOrDefault(slab) == slab.Cells.Length - slab.FreeWords)
                    indices.Add(slab, i);
            }

            // When the old reserve is first created, copy high-water
            // survivors directly into it. Later minor passes leave it fixed.
            if (!major && promotionSpace is null && nextOld is > 0 and <= ProcessTermNames.LastFibonacciSlabWords)
                plan.PreparePromotion((int)nextOld);
            foreach (var block in blocks.Values)
            {
                if (!marked.Contains(block.Identity) || !indices.TryGetValue(block.Slab, out int index))
                    continue;
                if (!ReferenceEquals(block.Slab, promotionSpace))
                    plan.Stage(index, block, !major && block.Identity <= highWaterIdentity508);
            }
            // On full sweep, pack old survivors back into available young
            // space. A slab that cannot fit stays in the ordinary arena.
            if (major && promotionSpace is not null && indices.TryGetValue(promotionSpace, out int oldIndex))
            {
                int mergeIndex = plan.LargestYoungSpace(indices.Values, oldIndex);
                foreach (var block in blocks.Values)
                    if (ReferenceEquals(block.Slab, promotionSpace) && marked.Contains(block.Identity))
                        plan.Stage(oldIndex, block, false, mergeIndex);
            }
            return plan;
        }
        catch
        {
            plan.Dispose();
            throw;
        }
    }

    private sealed class Evacuation(ProcessTermHeap heap, int live) : IDisposable
    {
        private readonly Dictionary<int, ProcessTermSlab> destinations = new();
        private readonly List<(ProcessTermSequence Block, ProcessTermSlab Slab, int Start)> moves = new(Math.Min(live, 16384));
        private bool committed;

        private ProcessTermSlab? promotion;

        internal void PreparePromotion(int words)
        {
            heap.slabs.EnsureCapacity(checked(heap.slabs.Count + 1));
            promotion = new ProcessTermSlab(words);
        }

        private ProcessTermSlab Destination(int index)
        {
            if (!destinations.TryGetValue(index, out var destination))
            {
                destinations.EnsureCapacity(destinations.Count + 1);
                destination = new ProcessTermSlab(heap.slabs[index].Cells.Length);
                destinations.Add(index, destination);
            }
            return destination;
        }

        internal int LargestYoungSpace(IEnumerable<int> indices, int oldIndex)
        {
            int largest = -1, available = 0;
            foreach (int index in indices)
            {
                if (index == oldIndex) continue;
                int free = destinations.TryGetValue(index, out var slab)
                    ? slab.FreeWords : heap.slabs[index].Cells.Length;
                if (free <= available) continue;
                largest = index;
                available = free;
            }
            return largest;
        }

        internal void Stage(int index, ProcessTermSequence block, bool promote, int mergeIndex = -1)
        {
            var destination = Destination(index);
            if (promote && promotion is not null && promotion.FreeWords >= block.AllocationWords526)
                destination = promotion;
            if (mergeIndex >= 0 && Destination(mergeIndex).FreeWords >= block.AllocationWords526)
                destination = Destination(mergeIndex);
            if (block.AllocationOffset526 < 0 ||
                block.AllocationWords526 > block.Slab.Cells.Length - block.AllocationOffset526 ||
                block.Slab.Cells.Disposed526)
                throw new InvalidOperationException(nameof(Evacuation));
            int offset = destination.ReservePacked(block.AllocationWords526);
            if (offset < 0) throw new InvalidOperationException(nameof(Evacuation));
            moves.Add((block, destination, offset));
        }

        internal void Commit()
        {
            if (moves.Count == 0) return;
            heap.allocationCandidates519.Clear();
            foreach (var move in moves)
                move.Block.Relocate(move.Slab, move.Start);
            foreach (var entry in destinations)
            {
                var source = heap.slabs[entry.Key];
                heap.slabs[entry.Key] = entry.Value;
                if (ReferenceEquals(source, heap.promotionSpace))
                    heap.promotionSpace = entry.Value;
                source.Dispose();
            }
            if (promotion is not null)
            {
                heap.slabs.Add(promotion);
                heap.promotionSpace = promotion;
                Interlocked.Add(ref heap.capacityWords, promotion.Cells.Length);
            }
            committed = true;
        }

        public void Dispose()
        {
            if (committed) return;
            promotion?.Dispose();
            foreach (var destination in destinations.Values)
                destination.Dispose();
        }
    }
}
