namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // Gate is held. BEAM registers, dictionary pairs, on-heap messages,
    // active imports and borrowed roots use registered frames. Off-heap
    // messages stay in their own custody until the post-GC import.
    private void TraceRoots(
        bool major,
        HashSet<Term> seen,
        HashSet<long> marked,
        long liveFragmentsAfter = long.MaxValue
    )
    {
        var pending = new Stack<Term>();
        foreach (var frame in frames)
            foreach (var root in frame.CollectionRoots)
                pending.Push(root);

        // erl_gc.c collect_live_heap_frags copies even unreferenced cells
        // allocated in fragments by this light BIF. Scan their real children.
        // The next collection has its own boundary and may reclaim them.
        if (fragmentCapacity != 0 && liveFragmentsAfter < identity)
            foreach (var block in blocks.Values)
                if (block.Identity > liveFragmentsAfter && block.Slab.BifFragment && marked.Add(block.Identity))
                    TraceCells(block, pending);

        // A minor sweep keeps even unreachable old owners. Their physical
        // children and the separate record definition must survive with them.
        if (!major)
            foreach (long id in oldBlocks508)
                TraceCells(blocks[id], pending);

        while (pending.TryPop(out var term))
        {
            if (ImmediateTermRoot.IsEmpty(term) || IsAuthenticatedLiteral801(term) || !seen.Add(term))
                continue;
            if (Storage(term) is ProcessTermSequence block)
            {
                _ = IsOwnedLocal(term);
                if (marked.Add(block.Identity))
                    TraceCells(block, pending);
                // These layouts are completely represented by their cells.
                // Maps, slices and closures can also carry semantic edges.
                if (term is Cons or TupleTerm or HamtBitmapTerm) continue;
            }
            foreach (var child in NativeMapOwnedRoots.Children(term))
                pending.Push(child);
        }
    }

    private void TraceCells(ProcessTermSequence block, Stack<Term> pending)
    {
        if (recordDefinitions.TryGetValue(block.Identity, out var definition))
            pending.Push(definition);
        var cells = block.Slab.Cells;
        // Reverse order keeps a long list spine from filling the work stack.
        for (int i = block.Count - 1; i >= 0; i--)
            pending.Push(cells[block.Offset + i]!);
    }
}
