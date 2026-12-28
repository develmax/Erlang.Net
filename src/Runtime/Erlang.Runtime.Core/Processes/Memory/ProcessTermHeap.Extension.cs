namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private ProcessTermSlab? absorbingFragment;

    internal bool IsAbsorbingFragment(ProcessTermSlab slab)
        => Monitor.IsEntered(Gate) && ReferenceEquals(absorbingFragment, slab)
            && ReferenceEquals(slab.FragmentOwner, this) && slab.FreeWords == 0;

    private ProcessTermSlab? trimmingYoung;

    internal bool IsTrimmingYoung(ProcessTermSlab slab)
        => Monitor.IsEntered(Gate) && ReferenceEquals(trimmingYoung, slab)
            && ReferenceEquals(slabs[0], slab);

    private sealed partial class Evacuation
    {
        private bool retainYoung;
        private ProcessTermSlab? extension;
        private ProcessTermSlab? emptySegment;
        private ProcessTermSlab? fullFragment;
        private int trimTo;
        private ProcessTermSequence[]? trimBlocks;

        internal bool CopiesCells => !retainYoung || trimBlocks is not null || extension is not null && fullFragment is null && heap.fragmentCapacity > 0;

        // When the complete copy would exceed max_heap_size, keep the old
        // addresses of the young heap and back only the growth with a new
        // segment. A fragment must actually fit there, alongside the pending
        // allocation. Its original storage stays charged until the move.
        internal bool TryExtendYoung(ulong limit, ulong requested, ulong warningCommitLimit)
        {
            if (!PacksProcessHeap || heap.promotionSpace is not null || heap.Hibernated
                || heap.oldBlocks508.Count != 0 || heap.BeamStack is null)
                return false;
            long additional = packedSize - heap.YoungCapacityWords;
            if (additional == 0 && heap.fragmentCapacity == 0)
            {
                retainYoung = true;

                return true;
            }
            if (additional < 0 && heap.fragmentCapacity == 0 && requested == 0)
            {
                // A second major collection can select the smaller class.
                // Retire only a physically empty segment of the exact size.
                foreach (var slab in heap.slabs)
                {
                    if (slab.SourceLocations || slab.Cells.Length != -additional || slab.FreeWords != slab.Cells.Length)
                        continue;
                    emptySegment = slab;
                    retainYoung = true;

                    return true;
                }

                return PrepareTrim(heap.slabs[0].Cells.Length + additional);
            }
            if (additional <= 0 || (ulong)additional < requested)
                return false;

            int used = 0;
            foreach (var move in moves)
            {
                if (!move.Block.Slab.BifFragment)
                    continue;
                used = checked(used + move.Block.AllocationWords526);
            }
            if ((ulong)used + requested > (ulong)additional ||
                (ulong)heap.PhysicalCapacityWords + (ulong)additional > limit)
            {
                // No second copy fits. An explicit kill=false allows a final
                // noncopying commitment within the host ceiling. Neither a full
                // copy nor a partial move can use this extra allowance.
                ulong finalWords = (ulong)heap.sourceLocationCapacity + (ulong)packedSize;
                if (requested != 0 || used != heap.fragmentCapacity || finalWords > Math.Max(limit, warningCommitLimit))
                    return false;
                if (used > 0 && !KeepFragment(used))
                    return false;
                additional -= used;
                used = 0;
                if (additional <= 0)
                {
                    retainYoung = true;

                    return true;
                }
            }
            heap.slabs.EnsureCapacity(checked(heap.slabs.Count + 1));
            extension = new ProcessTermSlab((int)additional, heap.SlabStorage, heap.YoungType);
            if (used > 0 && extension.ReservePacked(used) != 0)
                throw new InvalidOperationException(nameof(Evacuation));
            retainYoung = true;

            return true;
        }

        private bool KeepFragment(int words)
        {
            foreach (var slab in heap.slabs)
            {
                if (!ReferenceEquals(slab.FragmentOwner, heap) || slab.FreeWords != 0 || slab.Cells.Length != words)
                    continue;
                fullFragment = slab;
                break;
            }
            if (fullFragment is null)
                return false;

            // Retain the entire fragment. A larger fragment may require
            // returning unused tail capacity on the original young slab.
            if (packedSize >= heap.capacityWords)
                return true;

            return heap.slabs.Count == 2 && ReferenceEquals(heap.slabs[1], fullFragment)
                && PrepareTrim(packedSize - words);
        }

        private bool PrepareTrim(long size)
        {
            var young = heap.slabs[0];
            if (young.SourceLocations || young.BifFragment || size <= 0 || size >= young.Cells.Length
                || heap.writableOffHeap != 0 || heap.allocatingSourceLocation)
                return false;
            // Local reference numbers are value words. Only movable regular
            // BinRefs and SubBits have a prepared link repair. Leave every
            // other raw layout at its original address.
            long live = 0;
            foreach (var move in moves)
            {
                var block = move.Block;
                if (!ReferenceEquals(block.Slab, young))
                    continue;
                if (block.AddressPublished || block.RawPayloadWords556 != 0
                    && !heap.magicReferences576.ContainsKey(block.Identity)
                    && !heap.resourceBits577.ContainsKey(block.Identity)
                    && !IsOrdinaryReference(block))
                    return false;
                live += block.AllocationWords526;
            }
            if (live > size)
                return false;
            trimBlocks = moves.Select(move => move.Block)
                .Where(block => ReferenceEquals(block.Slab, young))
                .OrderBy(block => block.AllocationOffset526)
                .ToArray();
            trimTo = (int)size;
            retainYoung = true;

            return true;
        }

        private static bool IsOrdinaryReference(ProcessTermSequence block)
            => block.Count == 0 && block.HeaderWords526 == OrdinaryReferenceNames.HeaderWords
                && block.RawPayloadWords556 == OrdinaryReferenceNames.DataWords
                && block.Slab.Cells.ReadHeader526(block.AllocationOffset526) == OrdinaryReferenceNames.Header
                && (IntPtr.Size == sizeof(uint) ||
                    (uint)block.Slab.Cells.ReadNumeric556(block.AllocationOffset526 + block.HeaderWords526)
                        == OrdinaryReferenceNames.Marker);

        private void CommitExtension()
        {
            if (trimBlocks is not null)
            {
                var young = heap.slabs[0];
                int previous = young.Cells.Length;
                heap.allocationCandidates519.Clear();
                heap.trimmingYoung = young;
                bool shrunk;
                try
                {
                    shrunk = young.TryTrimYoung(heap, trimTo, trimBlocks);
                }
                finally
                {
                    heap.trimmingYoung = null;
                }
                // A declined realloc can still have a compacted prefix.
                binaryMove?.Commit(heap);
                if (!shrunk)
                {
                    committed = true;

                    return;
                }
                Interlocked.Add(ref heap.capacityWords, trimTo - previous);
            }
            if (fullFragment is not null)
            {
                heap.absorbingFragment = fullFragment;
                try
                {
                    fullFragment.AbsorbFragment(heap);
                }
                finally
                {
                    heap.absorbingFragment = null;
                }
                heap.allocationCandidates519.Clear();
            }
            if (extension is not null)
            {
                int offset = 0;
                foreach (var move in moves)
                {
                    var block = move.Block;
                    var source = block.Slab;
                    if (!source.BifFragment)
                        continue;
                    int from = block.AllocationOffset526;
                    int words = block.AllocationWords526;
                    block.Relocate(extension, offset);
                    source.Release(from, words);
                    offset += words;
                }
                binaryMove?.Commit(heap);
                heap.slabs.Add(extension);
                Interlocked.Add(ref heap.capacityWords, extension.Cells.Length);
                heap.allocationCandidates519.Clear();
            }
            if (emptySegment is not null)
            {
                heap.slabs.Remove(emptySegment);
                Interlocked.Add(ref heap.capacityWords, -emptySegment.Cells.Length);
                heap.allocationCandidates519.Clear();
                emptySegment.Dispose();
            }
            heap.growOnNextSweep = deferGrowth;
            committed = true;
        }
    }
}
