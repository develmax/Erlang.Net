namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // Code line tables belong to the module in ERTS. Keep their owned mirrors
    // in segregated native slabs and charge all of them to evacuation peaks.
    // Only the callback-free final adoption runs with this flag under Gate.
    private bool allocatingSourceLocation;
    private long sourceLocationCapacity;
    private long PhysicalCapacityWords => CapacityWords + sourceLocationCapacity;

    // The decoded location path uses the same segregated slabs. It
    // materializes only immutable data and cannot call back into the VM.
    internal Term MaterializeLocation(BeamLineRecipe recipe)
    {
        if (!Monitor.IsEntered(Gate) || allocatingSourceLocation)
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        allocatingSourceLocation = true;
        try
        {
            return recipe.Materialize(this);
        }
        finally
        {
            allocatingSourceLocation = false;
        }
    }

    internal Term AdoptSourceLocation(
        Term value,
        ProcessTermConstruction custody,
        PreparedMapGraph maps,
        PreparedMapGraphUse admitted
    )
    {
        if (!Monitor.IsEntered(Gate) || allocatingSourceLocation)
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        allocatingSourceLocation = true;
        try
        {
            return AdoptGuest507(
                value,
                custody,
                maps,
                admitted
            );
        }
        finally
        {
            allocatingSourceLocation = false;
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
