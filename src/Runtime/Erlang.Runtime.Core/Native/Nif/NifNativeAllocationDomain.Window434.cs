namespace Erlang;

internal sealed partial class NifNativeAllocationDomain
{
    private readonly Dictionary<long, NifAllocationScanOwner> scanOwners434 = new();

    internal void RegisterScanOwner434(long membership, NifNativeAllocationOwner owner, string module)
    {
        var row = new NifAllocationScanOwner(membership, new(owner), module);
        lock (gate)
        {
            if (!owners.ContainsKey(membership)) throw new InvalidOperationException(AllocatorGatherNames.Membership);
            scanOwners434.Add(membership, row);
        }
    }

    internal AllocatorBlockWindow[] CaptureWindow434()
    {
        NifAllocationScanOwner[] published;
        lock (gate) published = scanOwners434.Values.ToArray();
        var result = new List<AllocatorBlockWindow>();
        // Never take owner.gate while holding domain.gate: ordinary allocation
        // commits in the opposite owner -> domain order.
        foreach (var row in published)
            if (row.Owner.TryGetTarget(out var owner)) result.AddRange(owner.CaptureWindow434(row.Membership, row.Module));

        return result.ToArray();
    }
}
