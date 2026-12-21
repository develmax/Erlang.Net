namespace Erlang;

internal sealed record DirtyNativeWorkerSnapshot(
    DirtyNativeKind Kind,
    int ThreadId,
    bool Alive,
    bool Quiesced,
    bool Joined
);
