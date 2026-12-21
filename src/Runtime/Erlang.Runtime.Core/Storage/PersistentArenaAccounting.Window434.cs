namespace Erlang;

internal sealed partial class PersistentArenaAccounting
{
    private readonly Dictionary<nint, (PersistentAllocationKind Kind, long Bytes)> owned434 = new();

    internal AllocatorBlockWindow[] CaptureWindow434()
    {
        lock (gate) return owned434.Values.Select(block => new AllocatorBlockWindow(
            block.Kind == PersistentAllocationKind.Pair ? AllocatorBackendNames.Literal : AllocatorBackendNames.LongLived,
            block.Kind == PersistentAllocationKind.Pair ? AllocatorGatherNames.LiteralType : AllocatorGatherNames.PersistentType,
            Term.A(AllocatorGatherNames.System),
            checked((ulong)block.Bytes)
        )).ToArray();
    }
}
