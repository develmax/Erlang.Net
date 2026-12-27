using System.Runtime.InteropServices;

namespace Erlang;

// A live block never moves. Offsets are tracked under the pool lock so a
// retired span can be cleared and reused without retaining a native free list.
internal sealed unsafe class NativeBlockCarrier
{
    private readonly NativeBlockPool pool;
    private readonly SortedList<int, int> live = new(1);
    private readonly nint address;
    private int end;

    internal int Capacity { get; }

    internal NativeBlockCarrier(NativeBlockPool pool, int required)
    {
        this.pool = pool;
        Capacity = Math.Max(NativeCarrierLayout.MinimumCapacity, NativeCarrierLayout.Aligned(required) * NativeCarrierLayout.MinimumBlocks);
        address = (nint)NativeMemory.AllocZeroed((nuint)Capacity);
        if (address == 0)
            throw new OutOfMemoryException();
    }

    internal int Offset(nint pointer) => checked((int)(pointer - address));

    internal bool TryTake(int bytes, out nint result)
    {
        int aligned = NativeCarrierLayout.Aligned(bytes);
        int offset = end;
        if (Capacity - offset < aligned)
        {
            offset = 0;
            for (int i = 0; i < live.Count; i++)
            {
                int next = live.Keys[i];
                if (next - offset >= aligned)
                    break;
                offset = next + NativeCarrierLayout.Aligned(live.Values[i]);
            }
            if (Capacity - offset < aligned)
            {
                result = 0;

                return false;
            }
        }

        live.Add(offset, bytes);
        end = Math.Max(end, offset + aligned);
        result = address + offset;

        return true;
    }

    internal void Retire(nint pointer, ulong bytes) => pool.Release(this, pointer, bytes);

    // The arena cannot borrow another slab at a constrained GC peak.
    // Keep the live prefix at its exact address and return only its tail.
    internal void Shrink(nint pointer, ulong previous, ulong bytes)
        => pool.Shrink(
            this,
            pointer,
            previous,
            bytes
        );

    internal void ShrinkLocked(nint pointer, ulong previous, ulong bytes)
    {
        int offset = Offset(pointer);
        int index = live.IndexOfKey(offset);
        if (index < 0 || (ulong)live.Values[index] != previous || bytes == 0 || bytes >= previous)
            throw new InvalidOperationException(AllocatorGatherNames.Membership);
        int size = checked((int)bytes);
        NativeMemory.Clear((byte*)pointer + size, (nuint)(previous - bytes));
        live[offset] = size;
        if (index == live.Count - 1)
            end = offset + NativeCarrierLayout.Aligned(size);
    }

    internal bool Release(nint pointer, ulong bytes)
    {
        int offset = Offset(pointer);
        int index = live.IndexOfKey(offset);
        if (index < 0 || (ulong)live.Values[index] != bytes)
            throw new InvalidOperationException();

        NativeMemory.Clear((void*)pointer, (nuint)bytes);
        live.RemoveAt(index);
        if (live.Count == 0)
        {
            NativeMemory.Free((void*)address);

            return true;
        }

        if (index == live.Count)
            end = live.Keys[index - 1] + NativeCarrierLayout.Aligned(live.Values[index - 1]);

        return false;
    }
}
