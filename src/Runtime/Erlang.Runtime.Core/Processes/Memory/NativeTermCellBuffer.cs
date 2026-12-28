using System.Runtime.InteropServices;

namespace Erlang;

// Heap-local physical words. Payload words own real GCHandle roots; raw header
// words contain source-defined numeric bits. Payload tagging is not yet ERTS.
// All ordinary accesses are serialized by the owning ProcessTermHeap.Gate.
internal sealed unsafe partial class NativeTermCellBuffer : IDisposable
{
    private nuint* pointer;
    private readonly NativeAllocationArena? storage;
    private byte[] kinds;
    private int rooted;
    private int headers;
    private int numericWords556;
    internal int Length => kinds.Length;
    internal int RootedTerms526 => rooted;
    internal int RawHeaders526 => headers;
    internal int RawNumericWords556 => numericWords556;
    internal bool Disposed526 => pointer == null;

    internal NativeTermCellBuffer(int words) : this(words, null, AllocatorGatherNames.HeapType) { }

    internal NativeTermCellBuffer(int words, NativeAllocationArena? storage, string type)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(words);
        if (!NativeWordLayout.Supported)
            throw new NotSupportedException(CellStorageNames.WordSize);
        kinds = new byte[words];
        this.storage = storage;
        nuint bytes = checked((nuint)words * (nuint)IntPtr.Size);
        pointer = storage is null
            ? (nuint*)NativeMemory.AllocZeroed(bytes)
            : (nuint*)storage.Allocate(type, bytes);
        if (pointer == null)
            throw new OutOfMemoryException();
    }

    ~NativeTermCellBuffer() => DisposeCore526();

    internal void ReturnToHeap()
    {
        storage?.ReturnToHeap((nint)pointer, checked((nuint)Length * (nuint)IntPtr.Size));
        GC.KeepAlive(this);
    }

    internal void AbsorbFragment(ProcessTermHeap owner, ProcessTermSlab slab)
    {
        if (storage is null || !ReferenceEquals(slab.Cells, this))
            throw new InvalidOperationException(AllocatorGatherNames.Membership);
        storage.AbsorbFragment(owner, slab, (nint)pointer);
        GC.KeepAlive(this);
    }

    internal bool MatchesFragment(NativeAllocationArena arena, nint address)
        => address != 0 && ReferenceEquals(storage, arena) && address == (nint)pointer;

    internal bool TryTrimYoung(ProcessTermHeap owner, ProcessTermSlab slab, int size)
    {
        if (!owner.IsTrimmingYoung(slab) || !ReferenceEquals(slab.Cells, this) || pointer == null ||
            size <= 0 || size >= Length)
            return false;
        for (int i = size; i < Length; i++)
        {
            if (kinds[i] != CellStorageNames.EmptyKind || pointer[i] != 0)
                return false;
        }

        return TryShrinkAllocation(size, false);
    }

    internal Term? this[int index]
    {
        get
        {
            Require526(index);
            Term? result = kinds[index] == CellStorageNames.TermKind
                ? (Term?)GCHandle.FromIntPtr((nint)pointer[index]).Target : null;
            GC.KeepAlive(this);

            return result;
        }
    }

    internal void WriteTerms526(Term[] values, int offset)
    {
        for (int index = 0; index < values.Length; index++)
        {
            int target = checked(offset + index);
            Require526(target);
            ArgumentNullException.ThrowIfNull(values[index]);
            GCHandle replacement = GCHandle.Alloc(values[index], GCHandleType.Normal);
            ClearCell526(target);
            pointer[target] = (nuint)GCHandle.ToIntPtr(replacement);
            kinds[target] = CellStorageNames.TermKind;
            rooted++;
        }
        GC.KeepAlive(this);
    }

    internal void WriteHeaders526(nuint[] values, int offset)
    {
        for (int index = 0; index < values.Length; index++)
        {
            int target = checked(offset + index);
            Require526(target);
            ClearCell526(target);
            pointer[target] = values[index];
            kinds[target] = CellStorageNames.HeaderKind;
            headers++;
        }
        GC.KeepAlive(this);
    }

    internal nuint ReadHeader526(int index)
    {
        Require526(index);
        if (kinds[index] != CellStorageNames.HeaderKind)
            throw new InvalidOperationException(CellStorageNames.NotHeader);
        nuint result = pointer[index];
        GC.KeepAlive(this);

        return result;
    }

    internal void WriteNumeric556(nuint[] values, int offset)
    {
        for (int index = 0; index < values.Length; index++)
        {
            int target = checked(offset + index);
            Require526(target);
            ClearCell526(target);
            pointer[target] = values[index];
            kinds[target] = CellStorageNames.NumericDataKind556;
            numericWords556++;
        }
        GC.KeepAlive(this);
    }

    internal nuint ReadNumeric556(int index)
    {
        Require526(index);
        if (kinds[index] != CellStorageNames.NumericDataKind556)
            throw new InvalidOperationException(CellStorageNames.NotNumeric556);
        nuint result = pointer[index];
        GC.KeepAlive(this);

        return result;
    }

    // Both ranges are reserved by the collector under the same heap gate.
    // Transfer each handle exactly once. No GCHandle allocation, callbacks
    // or pointer publication can intervene in the commit loop.
    internal void MoveTo(
        NativeTermCellBuffer destination,
        int source,
        int target,
        int length
    )
    {
        for (int i = 0; i < length; i++)
        {
            byte kind = kinds[source + i];
            destination.pointer[target + i] = pointer[source + i];
            destination.kinds[target + i] = kind;
            pointer[source + i] = 0;
            kinds[source + i] = CellStorageNames.EmptyKind;
            switch (kind)
            {
                case CellStorageNames.TermKind:
                    rooted--;
                    destination.rooted++;
                    break;
                case CellStorageNames.HeaderKind:
                    headers--;
                    destination.headers++;
                    break;
                case CellStorageNames.NumericDataKind556:
                    numericWords556--;
                    destination.numericWords556++;
                    break;
            }
        }
        GC.KeepAlive(destination);
        GC.KeepAlive(this);
    }

    internal void Clear526(int offset, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (offset > Length - length)
            throw new ArgumentOutOfRangeException(nameof(length));
        ObjectDisposedException.ThrowIf(pointer == null, this);
        for (int index = offset; index < offset + length; index++)
            ClearCell526(index);
        GC.KeepAlive(this);
    }

    private void Require526(int index)
    {
        ObjectDisposedException.ThrowIf(pointer == null, this);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
    }

    private void ClearCell526(int index)
    {
        if (kinds[index] == CellStorageNames.TermKind)
        {
            GCHandle.FromIntPtr((nint)pointer[index]).Free();
            rooted--;
        }
        else if (kinds[index] == CellStorageNames.HeaderKind)
            headers--;
        else if (kinds[index] == CellStorageNames.NumericDataKind556)
            numericWords556--;
        pointer[index] = 0;
        kinds[index] = CellStorageNames.EmptyKind;
    }

    private void DisposeCore526()
    {
        if (pointer == null)
            return;
        for (int index = 0; index < kinds.Length; index++)
            ClearCell526(index);
        if (storage is null)
            NativeMemory.Free(pointer);
        else
            storage.Release((nint)pointer);
        pointer = null;
    }

    public void Dispose()
    {
        DisposeCore526();
        GC.SuppressFinalize(this);
    }
}
