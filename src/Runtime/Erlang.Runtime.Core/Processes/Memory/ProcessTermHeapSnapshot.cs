namespace Erlang;

internal readonly record struct ProcessTermHeapSnapshot(
    long CapacityWords,
    long LivePayloadWords,
    int Blocks,
    int RootFrames
);
