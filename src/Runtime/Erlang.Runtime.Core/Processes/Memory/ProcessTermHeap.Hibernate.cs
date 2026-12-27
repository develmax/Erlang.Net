namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal bool Hibernated { get; private set; }

    // A limited arena can reject a second native slab even though its live
    // state fits comfortably in the existing allocation. Only an unpublished
    // single-slab graph made entirely of rooted terms can take this path.
    private void ShrinkHibernationInPlace()
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (!Hibernated || closing || slabs.Count != 1 || promotionSpace is not null ||
            ManagedStackWords != 0 || BeamStackWords != 0 || blocks.Count == 0 ||
            magicReferences576.Count != 0 || resourceBits577.Count != 0 || writableOffHeap != 0 ||
            frames.Any(frame => frame.BorrowedBlock is not null))
            return;

        var source = slabs[0];
        int previous = source.Cells.Length;
        int live = previous - source.FreeWords;
        if (live <= 0 || live != occupiedWords || live >= previous - HibernateReserve)
            return;
        ProcessTermSequence[] ordered;
        try
        {
            ordered = blocks.Values.OrderBy(block => block.AllocationOffset526).ToArray();
        }
        catch (OutOfMemoryException)
        {
            return;
        }
        int size = live + HibernateReserve;
        allocationCandidates519.Clear();
        if (source.TryShrinkForHibernate(ordered, live, size))
            Interlocked.Add(ref capacityWords, size - previous);
    }

    // A limited, nonmoving minor may have enough room for the final heap
    // even though it could not hold a second copy. Only grow the missing
    // young portion and leave space for the actual old reserve.
    internal void RestoreResumedMinimum(
        ulong limit,
        ulong oldReserve,
        bool warnOnly,
        ulong outside = 0
    )
    {
        lock (Gate)
        {
            if (closing || promotionSpace is not null ||
                MinimumHeapWords > ProcessTermNames.LastFibonacciSlabWords)
                return;
            ulong young = (ulong)YoungCapacityWords;
            if (young >= MinimumHeapWords) return;
            if (TryPromoteCompactSource(limit, oldReserve, warnOnly)) return;
            if (BinaryHibernation.TryPromote(
                this,
                limit,
                oldReserve,
                warnOnly,
                outside
            )) return;
            ulong missing = MinimumHeapWords - young;
            ulong used = checked((ulong)PhysicalCapacityWords + oldReserve);
            if (used <= limit && missing <= limit - used)
                AddSlab(checked((int)missing));
        }
    }

    // A compact, rooted-only survivor set can become the actual old slab.
    // This is a noncopying fallback. Complete the in-place move and shrink
    // before acquiring a new young slab. There is no second source allocation
    // and the ordinary source-plus-destination preflight remains unchanged.
    private bool TryPromoteCompactSource(ulong limit, ulong oldReserve, bool warnOnly)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        // The guard debits mailbox fragments, stack and shared binaries from
        // limit before entry. Both the old state and the requested young
        // minimum must independently fit. A warning-only final commitment
        // requires an explicit per-process choice and fits one host size class.
        if (oldReserve == 0 || limit < MinimumHeapWords ||
            oldReserve > ProcessTermNames.LastFibonacciSlabWords - MinimumHeapWords ||
            (!warnOnly && oldReserve > limit - MinimumHeapWords) ||
            slabs.Count != 1 || (ulong)PhysicalCapacityWords > limit || allocatingSourceLocation ||
            BeamStackWords != 0 || blocks.Count == 0 || blocks.Count != oldBlocks508.Count ||
            magicReferences576.Count != 0 || resourceBits577.Count != 0 || writableOffHeap != 0 ||
            frames.Any(frame => frame.BorrowedBlock is not null))
            return false;

        ProcessTermSlab source = slabs[0];
        int previous = source.Cells.Length;
        int live = previous - source.FreeWords;
        if (live <= 0 || live != occupiedWords || (ulong)live >= oldReserve ||
            (ulong)ManagedStackWords > oldReserve - (ulong)live ||
            oldReserve >= (ulong)previous || !blocks.Keys.All(oldBlocks508.Contains))
            return false;

        ProcessTermSequence[] ordered;
        try
        {
            slabs.EnsureCapacity(2);
            ordered = blocks.Values.OrderBy(block => block.AllocationOffset526).ToArray();
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
        allocationCandidates519.Clear();
        if (!source.TryShrinkForHibernate(
            ordered,
            live,
            (int)oldReserve,
            promote: true
        )) return false;
        Interlocked.Add(ref capacityWords, (int)oldReserve - previous);
        FinishResumedPromotion(source);

        return true;
    }

    private void FinishResumedPromotion(ProcessTermSlab old)
    {
        // The old slab already owns all live cells. If acquiring the new
        // young arena fails, it remains an ordinary slab for retirement.
        try
        {
            AddSlab((int)MinimumHeapWords);
        }
        catch
        {
            old.Cells.ReturnToHeap();
            throw;
        }
        promotionSpace = old;
    }
}
