namespace Erlang;

internal readonly record struct PersistentArenaOwnerState(
    PersistentArenaInfo? Active,
    bool Closed,
    PersistentArenaAllocationReport Allocations
);
