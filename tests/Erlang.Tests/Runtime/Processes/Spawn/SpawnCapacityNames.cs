namespace Erlang.Tests;

internal static class SpawnCapacityNames
{
    internal const string Test = "runtime/spawn-policy/full-table-before-monitor-alias-and-signal-preservation";
    internal const string Sentinel = "unrelated_signal";
    internal const string Failure = "Process table exhaustion changed an existing message, alias, child, spawn frame or failure reply.";
}
