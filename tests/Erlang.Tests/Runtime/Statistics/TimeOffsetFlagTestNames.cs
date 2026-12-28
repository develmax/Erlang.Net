namespace Erlang.Tests;

internal static class TimeOffsetFlagTestNames
{
    private const string Prefix = "runtime/time-offset/";
    internal const string Modes = Prefix + "profiles-invalid-and-repeat";
    internal const string Concurrent = Prefix + "single-finalization-contenders";
    internal const string Aliases = Prefix + "priority-custom-tag-alias-and-flush";
    internal const string AliasLifetime = Prefix + "nonterminal-alias-lifetime";
    internal const string Drift = Prefix + "multi-change-and-clock-consistency";
    internal const string Shutdown = Prefix + "monitor-retirement-and-correction-shutdown";
    internal const string Failed = "Time offset invariant failed";
    internal const string Tag = "clock_test_tag";
    internal const string Marker = "ordinary";
    internal const string Invalid = "invalid";
    internal const int Repetitions = 8;
    internal const int LeapSeconds = 30;
}
