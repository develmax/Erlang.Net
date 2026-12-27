namespace Erlang;

// Each search owns its output until the result terms or slices have been
// built. Single matches stay inline. Both global search algorithms grow
// binary_find storage from ten slots as in erl_bif_binary.c. The host hit
// uses two bounded indices and needs no slots for tagged Eterm values.
internal sealed unsafe class BinarySearchHits(NativeAllocationArena storage, bool global) : IDisposable
{
    private BinarySearchHit first;
    private nint pointer;
    private int capacity;
    private bool disposed;

    internal int Count { get; private set; }

    internal BinarySearchHit this[int index]
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);

            return global ? ((BinarySearchHit*)pointer)[index] : first;
        }
    }

    internal void Add(BinarySearchHit value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!global)
        {
            if (Count != 0) throw new InvalidOperationException();
            first = value;
        }
        else
        {
            if (Count == capacity) Grow();
            ((BinarySearchHit*)pointer)[Count] = value;
        }
        Count++;
    }

    private void Grow()
    {
        if (capacity > int.MaxValue / 2)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        int next = capacity == 0 ? BinarySearchParameters.InitialMatchCapacity : capacity * 2;
        ulong bytes = checked((ulong)next * (ulong)sizeof(BinarySearchHit));
        if (bytes > (ulong)nint.MaxValue)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);

        // The old block remains valid until its replacement has been acquired.
        // A new threshold may put the replacement on a different carrier.
        nint replacement = storage.Allocate(AllocatorGatherNames.SearchType, bytes);
        if (pointer != 0)
        {
            var source = new ReadOnlySpan<BinarySearchHit>((void*)pointer, Count);
            source.CopyTo(new Span<BinarySearchHit>((void*)replacement, next));
            storage.Release(pointer);
        }
        pointer = replacement;
        capacity = next;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (pointer != 0)
        {
            storage.Release(pointer);
            pointer = 0;
        }
    }
}
