namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private bool CanCopy(bool major, int deadCount)
    {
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
        => PrepareBudgetedEvacuation(major, marked, nextOld, ulong.MaxValue, new List<Move>());

    private Evacuation? PrepareBudgetedEvacuation(
        bool major,
        HashSet<long> marked,
        ulong nextOld,
        ulong arenaLimit,
        List<Move> moves)
    {
        if (closing || (marked.Count == 0 && (!major || slabs.Count < 2))) return null;
        moves.EnsureCapacity(Math.Min(marked.Count, 16384));
        var plan = new Evacuation(this, moves);
        try
        {
            var occupied = new Dictionary<ProcessTermSlab, (long Total, int Live)>(slabs.Count);
            var fixedSlabs = new HashSet<ProcessTermSlab>();
            foreach (var frame in frames)
                if (frame.BorrowedBlock is { } borrowed && ReferenceEquals(borrowed.Owner, this))
                    fixedSlabs.Add(borrowed.Slab);
            foreach (var block in blocks.Values)
            {
                var slab = block.Slab;
                ref var words = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(
                    occupied, slab, out _);
                words.Total += block.AllocationWords526;
                if (major && marked.Contains(block.Identity))
                    words.Live += block.AllocationWords526;
                if (block.AddressPublished || (!major && oldBlocks508.Contains(block.Identity)))
                    fixedSlabs.Add(slab);
            }

            var indices = new Dictionary<ProcessTermSlab, int>(slabs.Count);
            long used = ManagedStackWords;
            for (int i = 0; i < slabs.Count; i++)
            {
                var slab = slabs[i];
                var words = occupied.GetValueOrDefault(slab);
                long allocated = slab.Cells.Length - slab.FreeWords;
                // Keep non-term reservations in the capacity floor.
                used += allocated - words.Total + words.Live;
                if (!fixedSlabs.Contains(slab) && words.Total == allocated)
                    indices.Add(slab, i);
            }

            if (major && slabs.Count > 1 && indices.Count != 0)
                plan.Compact(indices, occupied, used);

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
            if (plan.Materialize(arenaLimit)) return plan;
            plan.Dispose();

            return null;
        }
        catch
        {
            plan.Dispose();
            throw;
        }
    }

    private sealed class Evacuation(ProcessTermHeap heap, List<Move> moves) : IDisposable
    {
        private readonly Dictionary<int, ProcessTermSlab> destinations = new();
        private HashSet<int>? retired;
        private bool committed;

        // Group whole survivor sets before reserving destinations. Each set
        // fits its original slab, so the plan never needs overflow buffers.
        internal void Compact(
            Dictionary<ProcessTermSlab, int> indices,
            Dictionary<ProcessTermSlab, (long Total, int Live)> occupied,
            long used)
        {
            long floor = Math.Max(used, heap.InitialSlabSize(ProcessTermNames.InitialReferenceSlabWords));
            long removable = heap.YoungCapacityWords - floor;
            if (removable <= 0) return;

            var candidates = new List<(int Words, int Index)>();
            for (int index = heap.slabs.Count - 1; index >= 0; index--)
            {
                var slab = heap.slabs[index];
                if (slab == heap.promotionSpace || !indices.ContainsKey(slab)) continue;
                int live = occupied.GetValueOrDefault(slab).Live;
                if (live == 0)
                {
                    // An empty source needs no destination. Remove it from
                    // the old-generation merge choices before staging.
                    if (slab.Cells.Length > removable) continue;
                    (retired ??= new()).Add(index);
                    indices.Remove(slab);
                    removable -= slab.Cells.Length;
                }
                else if (live < slab.Cells.Length)
                    candidates.Add((live, index));
            }
            candidates.Sort();
            int first = 0;
            for (int last = candidates.Count - 1; first < last; last--)
            {
                var target = candidates[last];
                int free = heap.slabs[target.Index].Cells.Length - target.Words;
                while (first < last && candidates[first].Words <= free)
                {
                    var source = candidates[first++];
                    var slab = heap.slabs[source.Index];
                    if (slab.Cells.Length > removable) continue;
                    (retired ??= new()).Add(source.Index);
                    indices[slab] = target.Index;
                    free -= source.Words;
                    removable -= slab.Cells.Length;
                }
            }
        }

        private ProcessTermSlab? promotion;
        private int promotionWords;
        private int promotionUsed;
        // Zero denotes an unused destination. A reserved empty replacement
        // has value one, so it is charged even if all its cells promote.
        private readonly int[] reservations = new int[heap.slabs.Count];

        internal void PreparePromotion(int words) => promotionWords = words;

        private int Used(int index) => Math.Max(0, reservations[index] - 1);

        internal bool Materialize(ulong limit)
        {
            if (moves.Count == 0) return true;
            ulong required = (ulong)heap.CapacityWords + (ulong)promotionWords;
            int count = 0;
            for (int i = 0; i < reservations.Length; i++)
            {
                if (reservations[i] == 0) continue;
                required += (ulong)heap.slabs[i].Cells.Length;
                count++;
            }
            if (required > limit) return false;

            // Allocate only after the entire source + destination peak fits.
            destinations.EnsureCapacity(count);
            if (promotionWords > 0)
            {
                heap.slabs.EnsureCapacity(checked(heap.slabs.Count + 1));
                promotion = new ProcessTermSlab(promotionWords);
                if (promotionUsed > 0) promotion.ReservePacked(promotionUsed);
            }
            for (int i = 0; i < reservations.Length; i++)
            {
                if (reservations[i] == 0) continue;
                var slab = new ProcessTermSlab(heap.slabs[i].Cells.Length);
                destinations.Add(i, slab);
                if (Used(i) > 0) slab.ReservePacked(Used(i));
            }

            return true;
        }

        internal int LargestYoungSpace(IEnumerable<int> indices, int oldIndex)
        {
            int largest = -1, available = 0;
            foreach (int index in indices)
            {
                if (index == oldIndex) continue;
                int free = heap.slabs[index].Cells.Length - Used(index);
                if (free <= available) continue;
                largest = index;
                available = free;
            }
            return largest;
        }

        internal void Stage(int index, ProcessTermSequence block, bool promote, int mergeIndex = -1)
        {
            if (block.AllocationOffset526 < 0 ||
                block.AllocationWords526 > block.Slab.Cells.Length - block.AllocationOffset526 ||
                block.Slab.Cells.Disposed526)
                throw new InvalidOperationException(nameof(Evacuation));
            int words = block.AllocationWords526;
            reservations[index] = Math.Max(1, reservations[index]);
            if (promote && promotionWords - promotionUsed >= words)
            {
                moves.Add(new Move(block, -1, promotionUsed));
                promotionUsed += words;
                return;
            }
            if (mergeIndex >= 0 && heap.slabs[mergeIndex].Cells.Length - Used(mergeIndex) >= words)
                index = mergeIndex;
            int offset = Used(index);
            if (heap.slabs[index].Cells.Length - offset < words)
                throw new InvalidOperationException(nameof(Evacuation));
            reservations[index] = checked(offset + words + 1);
            moves.Add(new Move(block, index, offset));
        }

        internal void Commit()
        {
            if (moves.Count == 0 && retired is null) return;
            heap.allocationCandidates519.Clear();
            foreach (var move in moves)
                move.Block.Relocate(move.Index < 0 ? promotion! : destinations[move.Index], move.Start);
            foreach (var entry in destinations)
            {
                var source = heap.slabs[entry.Key];
                heap.slabs[entry.Key] = entry.Value;
                if (ReferenceEquals(source, heap.promotionSpace))
                    heap.promotionSpace = entry.Value;
                source.Dispose();
            }
            if (retired is not null)
            {
                // All old indices remain valid until every move is published.
                int write = 0;
                long released = 0;
                for (int i = 0; i < heap.slabs.Count; i++)
                {
                    var slab = heap.slabs[i];
                    if (retired.Contains(i))
                    {
                        released += slab.Cells.Length;
                        slab.Dispose();
                    }
                    else heap.slabs[write++] = slab;
                }
                heap.slabs.RemoveRange(write, retired.Count);
                Interlocked.Add(ref heap.capacityWords, -released);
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
