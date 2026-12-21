namespace Erlang.Tests;

internal static class DebugDirtyTestNames
{
    internal const string Module = "erts_debug";
    internal const string Cpu = "dirty_cpu";
    internal const string Io = "dirty_io";
    internal const string Dispatch = "dirty";
    internal const string Normal = "normal";
    internal const string ExitFunction = "exit";
    internal const string KillSignal = "kill";
    internal const string KilledReason = "killed";
    internal const string Values = "HOST debug dirty3 actual scheduler kinds and original error arguments";
    internal const string Copies = "HOST debug dirty3 genuine independent heap copies and resource identity";
    internal const string Reschedule = "HOST debug dirty3 CPU IO normal physical transition queues";
    internal const string Messages = "HOST debug dirty3 actual send and ready done protocol";
    internal const string Exiting = "HOST debug dirty3 post-exit physical work and real big allocation";
    internal const string Binding = "HOST debug dirty3 atomic registration owner and source gates";
    internal const string Failure = "Debug dirty native source ownership invariant failed";
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);
}
