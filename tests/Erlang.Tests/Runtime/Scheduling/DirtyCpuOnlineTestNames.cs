namespace Erlang.Tests;

internal static class DirtyCpuOnlineTestNames
{
    private const string Prefix = "runtime/dirty-cpu-online/";
    internal const string Configuration = Prefix + "configuration-and-arguments";
    internal const string Relative = Prefix + "normal-scheduler-relative-scaling";
    internal const string Concurrent = Prefix + "concurrent-writers-observe-prior-request";
    internal const string Physical = Prefix + "busy-suspension-and-queue-reactivation";
    internal const string Paused = Prefix + "multi-scheduling-and-statistics";
    internal const string Startup = Prefix + "partial-startup-joins-cpu-workers";
    internal const string Failure = "Dirty CPU online invariant failed";
    internal const string Injected = "Dirty CPU worker startup fault";
    internal const string Probe = "dirty_cpu_online_probe";
    internal const string Body = "worker";
    internal const int WideBit = 100;
    internal const int PollMilliseconds = 1;
    internal const int ChangeRounds = 16;
}
