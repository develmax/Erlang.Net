namespace Erlang;

internal static class CpuTopologyMessages
{
    // OTP-29.2.1 erts/emulator/beam/bif.c, system_flag_2 (Apache-2.0).
    internal const string Deprecated = "A call to erlang:system_flag(cpu_topology, _) was made.\n" +
        "The cpu_topology argument is deprecated and scheduled\n" +
        "for removal in Erlang/OTP 18. For more information\n" +
        "see the erlang:system_flag/2 documentation.\n";
    internal const string DeprecatedSchedulerBinding = "A call to erlang:system_flag(scheduler_bind_type, _) was\n" +
        "made. The scheduler_bind_type argument is deprecated and\n" +
        "scheduled for removal in Erlang/OTP 18. For more\n" +
        "information see the erlang:system_flag/2 documentation.\n";
}
