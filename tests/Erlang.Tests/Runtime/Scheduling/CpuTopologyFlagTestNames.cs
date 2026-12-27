namespace Erlang.Tests;

internal static class CpuTopologyFlagTestNames
{
    private const string Prefix = "runtime/cpu-topology-flag/";
    internal const string Exchange = Prefix + "public-internal-and-helper-exchanges";
    internal const string Invalid = Prefix + "invalid-input-keeps-defined-topology";
    internal const string Warnings = Prefix + "deprecated-warning-mapping-and-receiver";
    internal const string Bindings = Prefix + "unbound-workers-and-offline-lanes";
    internal const string Failure = "CPU topology flag invariant failed";
    internal const int Logical = 42;
}
