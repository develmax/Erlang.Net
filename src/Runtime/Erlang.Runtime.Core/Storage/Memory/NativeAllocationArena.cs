using System.Runtime.InteropServices;

namespace Erlang;

// Per-runtime holder for native spans with different owning heap locks. Only
// immutable placement metadata is retained. The ledger cannot root a slab,
// process, term graph or finalizable owner. Lock order: owner, arena, pool.
internal sealed class NativeAllocationArena(string allocator)
{
    private readonly object gate = new();
    private readonly Dictionary<nint, Entry> spans = new();
    private NativeBlockPool? pool;

    private readonly record struct Entry(string Type, ulong Bytes, NativeBlockCarrier? Carrier);

    internal bool Enabled => Volatile.Read(ref pool) is not null;
    internal int LiveCarriers => Volatile.Read(ref pool)?.LiveCarriers ?? 0;

    internal void Activate(ulong threshold)
    {
        lock (gate)
        {
            if (pool is null)
                Volatile.Write(ref pool, new NativeBlockPool(threshold));
            else
                pool.SetThreshold(threshold);
        }
    }

    internal nint Allocate(string type, ulong bytes)
    {
        ArgumentOutOfRangeException.ThrowIfZero(bytes);
        lock (gate)
        {
            // Reserve metadata before taking a physical span. Old single
            // blocks keep their original free path across reconfiguration.
            spans.EnsureCapacity(checked(spans.Count + 1));
            nint address = NativeBlockPool.Allocate(pool, bytes, out NativeBlockCarrier? carrier);
            try
            {
                spans.Add(address, new(type, bytes, carrier));

                return address;
            }
            catch
            {
                NativeBlockPool.Free(address, bytes, carrier);
                throw;
            }
        }
    }

    // A nonmoving full sweep can keep a live old slab as ordinary
    // storage. Change its owner without freeing or resizing its cells.
    internal void ReturnToHeap(nint address, nuint bytes)
    {
        lock (gate)
        {
            if (!spans.TryGetValue(address, out Entry span) || span.Bytes != bytes ||
                span.Type != AllocatorGatherNames.OldHeapType)
                throw new InvalidOperationException(AllocatorGatherNames.Membership);
            spans[address] = span with { Type = AllocatorGatherNames.HeapType };
        }
    }

    // Only a selected, entirely live BIF fragment can join the process
    // heap. Mailbox fragments and old-generation returns have other owners.
    internal void AbsorbFragment(ProcessTermHeap owner, ProcessTermSlab slab, nint address)
    {
        if (!owner.IsAbsorbingFragment(slab) || !slab.Cells.MatchesFragment(this, address))
            throw new InvalidOperationException(AllocatorGatherNames.Membership);
        lock (gate)
        {
            ulong bytes = (ulong)slab.Cells.Length * (ulong)IntPtr.Size;
            if (!spans.TryGetValue(address, out Entry span) || span.Bytes != bytes ||
                span.Type != AllocatorGatherNames.FragmentType)
                throw new InvalidOperationException(AllocatorGatherNames.Membership);
            spans[address] = span with { Type = AllocatorGatherNames.HeapType };
        }
    }

    internal unsafe nint Shrink(nint address, nuint bytes, bool promote)
    {
        lock (gate)
        {
            if (!spans.TryGetValue(address, out Entry span) || bytes == 0 || bytes >= span.Bytes)
                throw new InvalidOperationException(AllocatorGatherNames.Membership);
            if (promote && span.Type != AllocatorGatherNames.HeapType)
                throw new InvalidOperationException(AllocatorGatherNames.Membership);
            nint next = address;
            if (span.Carrier is { } carrier)
                carrier.Shrink(address, span.Bytes, bytes);
            else
            {
                // A dedicated native allocation may move. Reuse the freed
                // dictionary slot so there is no allocation after realloc.
                next = (nint)NativeMemory.Realloc((void*)address, bytes);
                if (next == 0)
                    throw new OutOfMemoryException();
                if (next != address)
                    spans.Remove(address);
            }
            // The old generation may retain the shrunken source in place.
            // Publish the extent and its new owner in the same observation.
            spans[next] = span with
            {
                Bytes = bytes,
                Type = promote ? AllocatorGatherNames.OldHeapType : span.Type
            };

            return next;
        }
    }

    internal void Release(nint address)
    {
        lock (gate)
        {
            if (!spans.Remove(address, out Entry span))
                throw new InvalidOperationException(AllocatorGatherNames.Membership);
            NativeBlockPool.Free(address, span.Bytes, span.Carrier);
        }
    }

    internal AllocatorBlockWindow[] CaptureWindow()
    {
        Term identity = Term.A(AllocatorGatherNames.System);
        lock (gate)
        {
            var result = new AllocatorBlockWindow[spans.Count];
            int index = 0;
            foreach (var (address, span) in spans)
                result[index++] = new(
                    allocator,
                    span.Type,
                    identity,
                    span.Bytes,
                    span.Carrier,
                    span.Carrier?.Offset(address) ?? 0
                );

            return result;
        }
    }
}
