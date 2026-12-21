namespace Erlang;

internal readonly record struct PersistentArenaInfo(
    int Count,
    long Memory,
    int Capacity,
    long ActualTableRequestedBytes,
    long ActivePairRequestedBytes
);
