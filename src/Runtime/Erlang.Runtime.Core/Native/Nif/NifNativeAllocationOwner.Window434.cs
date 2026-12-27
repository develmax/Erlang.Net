namespace Erlang;

internal sealed unsafe partial class NifNativeAllocationOwner
{
    internal void RegisterWindow434(string module)
    {
        lock (gate)
        {
            if (domain is null || domainEnded) throw new InvalidOperationException(AllocatorGatherNames.Membership);
            domain.RegisterScanOwner434(domainMembership, this, module);
        }
    }

    internal AllocatorBlockWindow[] CaptureWindow434(long membership, string module)
    {
        lock (gate)
        {
            if (domainEnded || domainMembership != membership) return [];

            // This actual pointer->size table is also the source of real
            // reallocate/free ownership validation. No shadow Term graph.
            return owned.Select(item => new AllocatorBlockWindow(
                AllocatorBackendNames.Driver,
                AllocatorGatherNames.NifType,
                Term.A(module),
                BackingRequest(item.Value.Size),
                item.Value.Carrier,
                item.Value.Carrier?.Offset(item.Key) ?? 0
            )).ToArray();
        }
    }
}
