namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // A committed, compact readonly heap is the accounting boundary for the
    // special hibernation sweep. A declined move retains the original peak.
    internal bool TryCompactReadonlyHibernate()
    {
        lock (Gate)
        {
            if (!Hibernated || closing || promotionSpace is not null || magicReferences576.Count == 0 ||
                ManagedStackWords != 0 || BeamStackWords != 0 || allocatingSourceLocation)
                return false;
            RemoveEmptyHibernateSlabs();

            return BinaryHibernation.TryShrink(this);
        }
    }

    // A provisional transport header must not cause an early kill. Reuse
    // actual collector edges and require *every* charged header to survive
    // this sweep, including distinct BinRefs for the same underlying binary.
    internal bool AllHibernatedBinaryChargesLive(bool major)
    {
        lock (Gate)
        {
            if (!Hibernated || closing || PrepareReadonlyBinaryMove() is null)
                return false;
            using var scratch = CollectionScratch.Rent(blocks.Count);
            TraceRoots(major, scratch.Seen, scratch.Marked);
            MarkResourceBinaryNodes577(scratch.Seen, major, scratch.Marked);
            foreach (long identity in magicReferences576.Keys)
                if (!scratch.Marked.Contains(identity) && (major || !oldBlocks508.Contains(identity)))
                    return false;

            return true;
        }
    }

    private BinaryMove? PrepareReadonlyBinaryMove()
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (magicReferences576.Count == 0 || resourceBits577.Count == 0 || writableOffHeap != 0 ||
            frames.Any(frame => frame.BorrowedBlock is not null))
            return null;
        var sweep = PrepareMagicSweep576(static _ => false, false, null);
        if (sweep is null || !CanMoveBinaryChain(sweep)) return null;
        foreach (var header in sweep.Survivors)
            if (header.OrdinaryBinary is not { WritableBinding: null } binary ||
                !ReferenceEquals(binary.Runtime, runtime))
                return null;
        foreach (var descriptor in resourceBits577.Values)
        {
            ProcessTermSequence block = descriptor.Block;
            // Validate identity and inspect flags before any read that could
            // normalize a formerly volatile descriptor.
            _ = RequireResourceBitsDescriptor577(block);
            nuint flags = block.Slab.Cells.ReadNumeric556(block.AllocationOffset526 + ResourceBinaryNames.BaseWord)
                & ResourceBinaryNames.FlagMask;
            if (flags != 0) return null;
            _ = ReadResourceBits577(block);
        }

        return new BinaryMove(sweep.Survivors, resourceBits577.Values.ToArray());
    }

    // This capability never escapes the heap gate. Only the fully checked
    // BinRef / SubBits, private dictionary pair and rooted term layouts may
    // opt in to native resizing. Ordinary GC retains its own copy preflight.
    internal sealed class BinaryHibernation
    {
        private readonly ProcessTermHeap heap;
        private readonly ProcessTermSlab source;
        private readonly ProcessTermSequence[] ordered;
        private readonly BinaryMove move;
        private readonly int live;

        private BinaryHibernation(ProcessTermHeap heap, BinaryMove move)
        {
            this.heap = heap;
            this.move = move;
            source = heap.slabs[0];
            live = source.Cells.Length - source.FreeWords;
            ordered = heap.blocks.Values.OrderBy(block => block.AllocationOffset526).ToArray();
        }

        internal bool Admits(ProcessTermSlab slab, ProcessTermSequence[] blocks)
            => Monitor.IsEntered(heap.Gate) && ReferenceEquals(source, slab) && ReferenceEquals(ordered, blocks);

        internal bool Admits(NativeTermCellBuffer cells, int count)
            => Monitor.IsEntered(heap.Gate) && ReferenceEquals(source.Cells, cells) && live == count;

        private static BinaryHibernation? Prepare(ProcessTermHeap heap)
        {
            if (!Monitor.IsEntered(heap.Gate))
                throw new InvalidOperationException(CellStorageNames.GateRequired);
            if (heap.slabs.Count != 1 || heap.allocatingSourceLocation || heap.BeamStackWords != 0 ||
                heap.slabs[0].SourceLocations || heap.slabs[0].BifFragment || heap.blocks.Count == 0 ||
                heap.PhysicalCapacityWords != heap.slabs[0].Cells.Length)
                return null;
            try
            {
                if (heap.PrepareReadonlyBinaryMove() is not { } move) return null;
                var plan = new BinaryHibernation(heap, move);
                if (plan.live <= 0 || plan.live != heap.occupiedWords ||
                    !plan.source.MatchesHibernateBlocks(plan.ordered, plan.live, plan))
                    return null;

                foreach (var block in plan.ordered)
                {
                    if (!ReferenceEquals(block.Owner, heap) ||
                        !heap.blocks.TryGetValue(block.Identity, out var active) || !ReferenceEquals(block, active))
                        return null;
                    if (heap.magicReferences576.ContainsKey(block.Identity) ||
                        heap.resourceBits577.ContainsKey(block.Identity))
                        continue;
                    if (block.IsPrivateDictionaryPair)
                    {
                        if (block.Count != 2 || block.HeaderWords526 != 1 || block.RawPayloadWords556 != 0 ||
                            block.Slab.Cells.ReadHeader526(block.AllocationOffset526) != EncodedMapHeader.Tuple(2))
                            return null;
                    }
                    else if (block.HeaderWords526 != 0 || block.RawPayloadWords556 != 0)
                        return null;
                }

                return plan;
            }
            catch (OutOfMemoryException)
            {
                return null;
            }
        }

        internal static bool TryShrink(ProcessTermHeap heap)
        {
            if (!heap.Hibernated || heap.closing || heap.promotionSpace is not null ||
                heap.ManagedStackWords != 0 || Prepare(heap) is not { } plan)
                return false;
            int previous = plan.source.Cells.Length;
            if (plan.live >= previous - HibernateReserve) return false;
            int size = plan.live + HibernateReserve;
            heap.allocationCandidates519.Clear();
            bool shrunk = plan.source.TryShrinkForHibernate(
                plan.ordered,
                plan.live,
                size,
                plan
            );
            // A refused realloc still leaves the live prefix compacted in
            // the original allocation. Repair every link in either case.
            plan.move.Commit(heap);
            if (shrunk)
                Interlocked.Add(ref heap.capacityWords, size - previous);

            return shrunk;
        }

        internal static bool TryPromote(
            ProcessTermHeap heap,
            ulong limit,
            ulong oldReserve,
            bool warnOnly,
            ulong outside
        )
        {
            // First hold the exact source and the old destination together.
            // The new young arena is acquired only after source retirement.
            // Even an explicit warning policy cannot enlarge the copy peak.
            ulong minimum = heap.MinimumHeapWords;
            ulong host = ProcessTermNames.LastFibonacciSlabWords;
            if (heap.closing || heap.promotionSpace is not null || oldReserve == 0 ||
                heap.magicReferences576.Count == 0 || heap.blocks.Count != heap.oldBlocks508.Count ||
                !heap.blocks.Keys.All(heap.oldBlocks508.Contains) ||
                outside > host || minimum > host - outside || oldReserve > host - outside - minimum ||
                oldReserve > limit || (ulong)heap.PhysicalCapacityWords > limit - oldReserve ||
                (!warnOnly && minimum > limit - oldReserve) ||
                Prepare(heap) is not { } plan || (ulong)plan.live > oldReserve ||
                (ulong)heap.ManagedStackWords > oldReserve - (ulong)plan.live)
                return false;

            ProcessTermSlab old;
            try
            {
                heap.slabs.EnsureCapacity(2);
                old = new ProcessTermSlab((int)oldReserve, heap.SlabStorage, AllocatorGatherNames.OldHeapType);
            }
            catch (OutOfMemoryException)
            {
                return false;
            }
            if (old.ReservePacked(plan.live) != 0)
            {
                old.Dispose();

                return false;
            }
            heap.allocationCandidates519.Clear();
            int offset = 0;
            foreach (var block in plan.ordered)
            {
                block.Relocate(old, offset);
                offset += block.AllocationWords526;
            }
            plan.move.Commit(heap);
            int previous = plan.source.Cells.Length;
            heap.slabs[0] = old;
            Interlocked.Add(ref heap.capacityWords, (int)oldReserve - previous);
            plan.source.Dispose();
            // If the following allocation fails, retirement still owns a
            // valid old slab and a fully repaired chain of native leases.
            heap.AddSlab((int)minimum);
            heap.promotionSpace = old;

            return true;
        }
    }
}
