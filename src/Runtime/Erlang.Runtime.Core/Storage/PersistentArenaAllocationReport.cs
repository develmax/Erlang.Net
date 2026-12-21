namespace Erlang;

internal readonly record struct PersistentArenaAllocationReport(
    long AllocatedPairBlocks,
    long AllocatedPairBytes,
    long AllocatedTableBlocks,
    long AllocatedTableBytes
);
