namespace Erlang;

internal sealed record DirtyNativePoolSnapshot(
    bool Closed,
    int CpuWorkers,
    int IoWorkers,
    int Pending,
    int Running,
    bool Joined,
    IReadOnlyList<DirtyNativeWorkerSnapshot> Workers
);
