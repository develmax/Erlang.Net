namespace Erlang;

internal sealed partial class PersistentArenaAccounting
{
    private readonly Dictionary<nint, (PersistentAllocationKind Kind, long Bytes, NativeBlockCarrier? Carrier)> owned434 = new();

    internal AllocatorBlockWindow[] CaptureWindow434()
    {
        lock (gate) return owned434.Select(pair => new AllocatorBlockWindow(
            pair.Value.Kind == PersistentAllocationKind.Pair ? AllocatorBackendNames.Literal : AllocatorBackendNames.LongLived,
            pair.Value.Kind == PersistentAllocationKind.Pair ? AllocatorGatherNames.LiteralType : AllocatorGatherNames.PersistentType,
            Term.A(AllocatorGatherNames.System),
            checked((ulong)pair.Value.Bytes),
            pair.Value.Carrier,
            pair.Value.Carrier?.Offset(pair.Key) ?? 0
        )).ToArray();
    }
}
