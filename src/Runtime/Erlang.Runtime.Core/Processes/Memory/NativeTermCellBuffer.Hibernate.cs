using System.Runtime.InteropServices;

namespace Erlang;

internal sealed unsafe partial class NativeTermCellBuffer
{
    // A matching count alone is insufficient. Validate the location of every
    // handle and every empty cell before moving any same-slab sequences.
    internal bool MatchesRootedReservations(ReadOnlySpan<bool> reservations)
    {
        if (pointer == null || reservations.Length != Length || headers != 0 || numericWords556 != 0)
            return false;
        for (int i = 0; i < Length; i++)
        {
            if (reservations[i])
            {
                if (kinds[i] != CellStorageNames.TermKind || pointer[i] == 0)
                    return false;
            }
            else if (kinds[i] != CellStorageNames.EmptyKind || pointer[i] != 0)
                return false;
        }
        GC.KeepAlive(this);

        return true;
    }

    // The owning slab has checked that all ranges are ordered, disjoint,
    // reserved and complete. Check the actual cell kinds and handle counts
    // too, including zero-valued numeric words and every intervening hole.
    internal bool MatchesReadonlyReservations(
        ReadOnlySpan<bool> reservations, ProcessTermSequence[] ordered, int live
    )
    {
        if (pointer == null || reservations.Length != Length || live != rooted + headers + numericWords556)
            return false;
        int cursor = 0, roots = 0, prefixes = 0, raw = 0;
        foreach (var block in ordered)
        {
            while (cursor < block.AllocationOffset526)
            {
                if (reservations[cursor] || kinds[cursor] != CellStorageNames.EmptyKind || pointer[cursor] != 0)
                    return false;
                cursor++;
            }
            int start = cursor;
            for (int i = 0; i < block.HeaderWords526; i++)
                if (kinds[cursor++] != CellStorageNames.HeaderKind) return false;
            prefixes += cursor - start;
            for (int i = 0; i < block.RawPayloadWords556; i++)
                if (kinds[cursor++] != CellStorageNames.NumericDataKind556) return false;
            raw += block.RawPayloadWords556;
            for (int i = 0; i < block.Count; i++, cursor++)
                if (kinds[cursor] != CellStorageNames.TermKind || pointer[cursor] == 0) return false;
            roots += block.Count;
        }
        for (; cursor < Length; cursor++)
            if (reservations[cursor] || kinds[cursor] != CellStorageNames.EmptyKind || pointer[cursor] != 0)
                return false;
        GC.KeepAlive(this);

        return roots == rooted && prefixes == headers && raw == numericWords556;
    }

    // A shrinking realloc has one caller-owned allocation before and after
    // success. The allocator is free to move its address. The owning heap
    // must first exclude every published address, borrow and raw payload.
    internal bool TryShrinkRooted(int live, int words, bool promote)
    {
        if (pointer == null || live != rooted || live <= 0 || words < live || words >= Length ||
            headers != 0 || numericWords556 != 0)
            return false;
        for (int i = 0; i < Length; i++)
            if (kinds[i] != (i < live ? CellStorageNames.TermKind : CellStorageNames.EmptyKind))
                return false;

        return TryShrinkAllocation(words, promote);
    }

    internal bool TryShrinkReadonly(ProcessTermHeap.BinaryHibernation permit, int live, int words)
    {
        if (!permit.Admits(this, live) || pointer == null || live <= 0 ||
            live != rooted + headers + numericWords556 || words < live || words >= Length)
            return false;
        for (int i = 0; i < Length; i++)
            if (i < live ? kinds[i] == CellStorageNames.EmptyKind
                : kinds[i] != CellStorageNames.EmptyKind || pointer[i] != 0)
                return false;

        return TryShrinkAllocation(words, false);
    }

    private bool TryShrinkAllocation(int words, bool promote)
    {
        // All fallible metadata work precedes realloc. On failure the old
        // buffer continues to own every handle in its compact prefix.
        byte[] nextKinds;
        nuint* next;
        try
        {
            nextKinds = kinds[..words];
            nuint bytes = checked((nuint)words * (nuint)IntPtr.Size);
            next = storage is null
                ? (nuint*)NativeMemory.Realloc(pointer, bytes)
                : (nuint*)storage.Shrink((nint)pointer, bytes, promote);
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
        if (next == null) return false;
        pointer = next;
        kinds = nextKinds;
        GC.KeepAlive(this);

        return true;
    }
}
