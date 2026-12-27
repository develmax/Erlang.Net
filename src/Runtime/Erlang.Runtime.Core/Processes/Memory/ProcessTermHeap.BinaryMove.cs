namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // A raw BinRef address may escape through a chain link or through a
    // SubBits origin. Move neither if either object can be externally held.
    // Magic, NIF and writable storage retains its original address contract.
    private bool CanMoveBinaryChain(MagicReferenceSweep? sweep)
    {
        if (sweep is null || BeamStack is null || LiteralDomain800 is not null
            || writableOffHeap != 0 || sweep.RegularCount != sweep.Survivors.Count)
            return false;
        foreach (var header in magicReferences576.Values)
            if (header.Kind != NativeOffheapKind.BinaryReference || header.OrdinaryBinary is not { IsWritable: false }
                || !header.Published || header.Block.AddressPublished)
                return false;
        foreach (var descriptor in resourceBits577.Values)
            if (!descriptor.Published || descriptor.Block.AddressPublished)
                return false;

        return true;
    }

    private sealed partial class Evacuation
    {
        private BinaryMove? binaryMove;

        internal void PrepareBinaryMove(MagicReferenceSweep sweep, HashSet<long> marked, bool major)
        {
            if (sweep.Survivors.Count == 0 || !moves.Any(move => heap.magicReferences576.ContainsKey(move.Block.Identity)))
                return;
            // MarkResourceBinaryNodes577 and the sweep have validated every
            // surviving descriptor and both chains under the same gate.
            var descriptors = heap.resourceBits577.Values
                .Where(descriptor => marked.Contains(descriptor.Block.Identity)
                    || !major && heap.oldBlocks508.Contains(descriptor.Block.Identity))
                .ToArray();
            binaryMove = new BinaryMove(sweep.Survivors, descriptors);
        }
    }

    // Prepare all bookkeeping before commit. Only the three-word BinRef and
    // its links move. Leased binary data, its address and its refcount stay
    // untouched. Rewrite each live origin before retiring any source slab.
    private sealed class BinaryMove(IReadOnlyList<NativeOffheapHeader> chain, ResourceBinaryDescriptor[] descriptors)
    {
        private readonly nuint[] cell = new nuint[1];

        internal void Commit(ProcessTermHeap heap)
        {
            // Clear preserves the capacity of the already larger source table.
            heap.magicAddresses576.Clear();
            nint next = 0;
            for (int index = chain.Count - 1; index >= 0; index--)
            {
                var header = chain[index];
                header.RefreshBinaryAddress();
                heap.magicAddresses576.Add(header.Address, header);
                var block = header.Block;
                cell[0] = (nuint)next;
                block.Slab.Cells.WriteNumeric556(cell, block.AllocationOffset526 + MagicReferenceNames.NextWord);
                next = header.Address;
            }
            heap.magicOffHeap576 = next;
            foreach (var descriptor in descriptors)
            {
                var block = descriptor.Block;
                cell[0] = (nuint)descriptor.BinRef.Address | ResourceBinaryNames.BoxedTag;
                block.Slab.Cells.WriteNumeric556(cell, block.AllocationOffset526 + ResourceBinaryNames.OriginWord);
            }
        }
    }
}
