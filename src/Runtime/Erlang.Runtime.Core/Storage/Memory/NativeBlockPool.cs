using System.Runtime.InteropServices;

namespace Erlang;

// The per-VM allocator only holds the last carrier with room for new blocks.
// Older carriers are kept alive by their owners and released on the last free.
internal sealed unsafe class NativeBlockPool(ulong initialThreshold)
{
    private readonly object gate = new();
    private ulong threshold = initialThreshold;
    // The atomics and counters owners have independent publication locks.
    // Keep separate carriers to prevent cross-owner reuse during a scan.
    private NativeBlockCarrier? current;
    private NativeBlockCarrier? counterCarrier;
    private int liveCarriers;

    internal int LiveCarriers
    {
        get
        {
            lock (gate) return liveCarriers;
        }
    }

    internal void SetThreshold(ulong bytes)
    {
        lock (gate) threshold = bytes;
    }

    internal static nint Allocate(
        NativeBlockPool? pool,
        ulong bytes,
        out NativeBlockCarrier? carrier,
        bool clear = true,
        bool counters = false
    )
    {
        if (pool is not null && bytes is > 0 and <= NativeCarrierLayout.MaximumSharedRequest)
        {
            lock (pool.gate)
            {
                if (bytes < pool.threshold)
                {
                    ref NativeBlockCarrier? next = ref (counters ? ref pool.counterCarrier : ref pool.current);
                    int size = checked((int)bytes);
                    if (next is null || !next.TryTake(size, out nint start))
                    {
                        next = new NativeBlockCarrier(pool, size);
                        pool.liveCarriers++;
                        if (!next.TryTake(size, out start))
                            throw new InvalidOperationException();
                    }

                    carrier = next;

                    return start;
                }
            }
        }

        carrier = null;
        nuint requested = checked((nuint)bytes);
        nint pointer = (nint)(clear ? NativeMemory.AllocZeroed(requested) : NativeMemory.Alloc(requested));

        return pointer != 0 ? pointer : throw new OutOfMemoryException();
    }

    internal static void Free(nint pointer, ulong bytes, NativeBlockCarrier? carrier)
    {
        if (carrier is null)
            NativeMemory.Free((void*)pointer);
        else
            carrier.Retire(pointer, bytes);
    }

    internal void Shrink(
        NativeBlockCarrier carrier,
        nint pointer,
        ulong previous,
        ulong bytes
    )
    {
        lock (gate) carrier.ShrinkLocked(pointer, previous, bytes);
    }

    internal void Release(NativeBlockCarrier carrier, nint pointer, ulong bytes)
    {
        lock (gate)
        {
            if (!carrier.Release(pointer, bytes))
                return;
            if (ReferenceEquals(current, carrier))
                current = null;
            if (ReferenceEquals(counterCarrier, carrier))
                counterCarrier = null;
            liveCarriers--;
        }
    }
}
