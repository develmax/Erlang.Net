namespace Erlang;

internal sealed record DirtyNativeSnapshot(
    bool Closed,
    int Pending,
    int Running,
    bool CpuAlive,
    bool IoAlive,
    int CpuThread,
    int IoThread,
    bool Joined
);
