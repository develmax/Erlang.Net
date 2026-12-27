namespace Erlang;

internal static class DirtyNativePoolParameters
{
    internal const int DefaultCpuWorkers = DirtyNativeSchedulerNames.WorkersPerKind;
    internal const int MinimumCpuWorkers = 1;
    internal const int MaximumCpuWorkers = 1024;
    internal const int Percent = 100;
    internal const int DefaultIoWorkers = DirtyNativeSchedulerNames.WorkersPerKind;
    internal const int MinimumIoWorkers = 1;
    internal const int MaximumIoWorkers = 1024;
}
