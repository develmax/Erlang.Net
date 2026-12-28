namespace Erlang;

internal sealed partial class ProcessTermSlab
{
    internal bool MatchesHibernateBlocks(
        ProcessTermSequence[] ordered, int live, ProcessTermHeap.BinaryHibernation? permit
    )
    {
        if (Cells.Disposed526 || SourceLocations || BifFragment || live != used.Length - freeWords519 ||
            (permit is not null ? !permit.Admits(this, ordered) :
                Cells.RootedTerms526 != live || Cells.RawHeaders526 != 0 || Cells.RawNumericWords556 != 0))
            return false;

        return MatchesMovableBlocks(ordered, live, permit is not null);
    }

    private bool MatchesMovableBlocks(ProcessTermSequence[] ordered, int live, bool allowHeaders)
    {
        int end = 0, count = 0;
        foreach (var block in ordered)
        {
            int source = block.AllocationOffset526;
            int span = block.AllocationWords526;
            if (block.AddressPublished || !ReferenceEquals(block.Slab, this) ||
                (!allowHeaders && (block.HeaderWords526 != 0 || block.RawPayloadWords556 != 0)) ||
                span <= 0 || source < end || source > used.Length - span ||
                used.AsSpan(source, span).Contains(false))
                return false;
            end = source + span;
            count += span;
        }

        return count == live && (!allowHeaders
            ? Cells.MatchesRootedReservations(used)
            : Cells.MatchesReadonlyReservations(used, ordered, live));
    }

    // Called during the actor's full sweep under the owning heap gate. An
    // ascending, leftward move cannot overwrite a later block. Equal offsets
    // are skipped because MoveTo also clears the transferred source cells.
    internal bool TryShrinkForHibernate(
        ProcessTermSequence[] ordered,
        int live,
        int size,
        ProcessTermHeap.BinaryHibernation? permit = null,
        bool promote = false
    )
    {
        if ((permit is not null && promote) || size >= used.Length || size <= live || !MatchesHibernateBlocks(ordered, live, permit))
            return false;

        return CompactAndShrink(
            ordered,
            live,
            size,
            permit,
            promote,
            null
        );
    }

    private bool CompactAndShrink(
        ProcessTermSequence[] ordered,
        int live,
        int size,
        ProcessTermHeap.BinaryHibernation? permit,
        bool promote,
        ProcessTermHeap? youngOwner
    )
    {
        bool[] resized;
        try
        {
            resized = new bool[size];
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
        Array.Fill(
            resized,
            true,
            0,
            live
        );
        int cursor = 0;
        foreach (var block in ordered)
        {
            if (cursor != block.AllocationOffset526)
                block.Relocate(this, cursor);
            cursor += block.AllocationWords526;
        }

        // Even if the native shrink is declined, the original capacity,
        // compacted handles and reservation map remain consistent.
        candidates519.Clear();
        firstFree519 = live;
        bool shrunk = youngOwner is not null ? Cells.TryTrimYoung(youngOwner, this, size)
            : permit is null ? Cells.TryShrinkRooted(live, size, promote) : Cells.TryShrinkReadonly(permit, live, size);
        if (!shrunk)
        {
            Array.Clear(used);
            Array.Fill(
                used,
                true,
                0,
                live
            );

            return false;
        }
        used = resized;
        freeWords519 = size - live;

        return true;
    }
}
