namespace Erlang;

internal sealed partial class ProcessTermSlab(int words, NativeAllocationArena? storage, string type) : IDisposable
{
    internal ProcessTermSlab(int words) : this(words, null, AllocatorGatherNames.HeapType) { }

    internal bool SourceLocations { get; init; }
    private ProcessTermHeap? fragmentOwner;
    internal ProcessTermHeap? FragmentOwner
    {
        get => fragmentOwner;
        init => fragmentOwner = value;
    }
    internal bool BifFragment => FragmentOwner is not null;

    internal void AbsorbFragment(ProcessTermHeap owner)
    {
        Cells.AbsorbFragment(owner, this);
        fragmentOwner = null;
    }

    // The active plan excludes borrows and published addresses. Check every
    // physical reservation again after dead cells have been released.
    internal bool TryTrimYoung(ProcessTermHeap owner, int size, ProcessTermSequence[] ordered)
    {
        int live = used.Length - freeWords519;
        if (!owner.IsTrimmingYoung(this) || size <= 0 || size >= used.Length ||
            live > size || SourceLocations || BifFragment || Cells.Disposed526 ||
            !MatchesMovableBlocks(ordered, live, true))
            return false;

        return CompactAndShrink(
            ordered,
            live,
            size,
            null,
            false,
            owner
        );
    }

    private bool[] used = new bool[words];
    private readonly Dictionary<int, int> candidates519 = new();
    private int firstFree519;
    private int freeWords519 = words;
    internal int FreeWords => freeWords519;
    internal bool Packed => firstFree519 == used.Length - freeWords519;

    // Only for a fresh to-space slab populated in increasing address order.
    internal int ReservePacked(int length)
    {
        if (!Packed || length <= 0 || length > freeWords519) return -1;
        int start = firstFree519;
        Array.Fill(
            used,
            true,
            start,
            length
        );
        firstFree519 += length;
        freeWords519 -= length;

        return start;
    }

    internal NativeTermCellBuffer Cells { get; } = new(words, storage, type);

    internal long ReservationCellVisits519 { get; private set; }

    internal bool HasFreeRun(int words)
    {
        if (words > freeWords519)
            return false;
        if (Packed)
            return true;
        int run = 0;
        for (int i = firstFree519; i < used.Length; i++)
        {
            run = used[i] ? 0 : run + 1;
            if (run == words)
                return true;
        }

        return false;
    }

    internal int Reserve(int length)
    {
        ObjectDisposedException.ThrowIf(Cells.Disposed526, this);
        if (freeWords519 < length)
            return -1;

        int start = candidates519.TryGetValue(length, out int saved)
            ? Math.Max(firstFree519, saved)
            : firstFree519;
        int run = 0;
        for (int index = start; index < used.Length; index++)
        {
            unchecked
            {
                ReservationCellVisits519++;
            }
            run = used[index] ? 0 : run + 1;
            if (run != length)
                continue;

            int offset = index + 1 - length;
            // Dictionary allocation must finish before committing the bitmap.
            // Prior positions cannot acquire a fit until Release clears hints.
            candidates519[length] = index + 1;
            Array.Fill(
                used,
                true,
                offset,
                length
            );
            freeWords519 -= length;
            if (offset == firstFree519)
            {
                firstFree519 = index + 1;
                while (firstFree519 < used.Length)
                {
                    unchecked
                    {
                        ReservationCellVisits519++;
                    }
                    if (!used[firstFree519])
                        break;
                    firstFree519++;
                }
            }

            return offset;
        }

        candidates519[length] = used.Length;

        return -1;
    }

    internal void Release(int offset, int length)
    {
        Cells.Clear526(offset, length);
        Array.Fill(
            used,
            false,
            offset,
            length
        );
        freeWords519 += length;
        firstFree519 = Math.Min(firstFree519, offset);
        // A release can bridge holes for every length, not only this length.
        candidates519.Clear();
    }

    public void Dispose() => Cells.Dispose();
}
