namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // A BEAM line table belongs to code in ERTS. Its managed frame mirror
    // still needs physical custody, but it isn't a guest copy-space request.
    internal void MarkSourceLocation(Term location)
    {
        var pending = new Stack<Term>();
        pending.Push(location);
        while (pending.TryPop(out var item))
        {
            if (Storage(item) is not ProcessTermSequence block || !ReferenceEquals(block.Owner, this)
                || block.SourceLocationMetadata) continue;
            block.SourceLocationMetadata = true;
            for (int i = 0; i < block.Count; i++) pending.Push(block[i]);
        }
    }

    internal ProcessTermAllocationSnapshot AllocationSnapshot567 => AllocationSnapshot(false);

    internal ProcessTermAllocationSnapshot AllocationSnapshot(bool excludeLocations)
    {
        lock (Gate)
        {
            long nursery = 0, survivor = 0, old = 0;
            foreach (var entry in blocks)
            {
                if (excludeLocations && entry.Value.SourceLocationMetadata) continue;
                long words = entry.Value.AllocationWords526;
                if (oldBlocks508.Contains(entry.Key))
                    old = checked(old + words);
                else if (entry.Key <= highWaterIdentity508)
                    survivor = checked(survivor + words);
                else
                    nursery = checked(nursery + words);
            }

            return new(
                nursery,
                survivor,
                old,
                reclaimedAllocationWords567
            );
        }
    }
}
