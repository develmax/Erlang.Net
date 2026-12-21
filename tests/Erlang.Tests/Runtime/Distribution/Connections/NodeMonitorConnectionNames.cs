namespace Erlang.Tests;

internal static class NodeMonitorConnectionNames
{
    internal const string Test = "runtime/distribution458/node-monitor-counts-cancellation-and-retired-generation";
    internal const string Failure = "Node monitor notification preceded retirement or lost registration count/cancellation";
    internal const string Monitor = "monitor_node";
    internal const string Down = "nodedown";
    internal const string SourceTest = "runtime/distribution458/source-monitor-wire-options-and-disconnect-order";
    internal const string Process = "process";
    internal const string Tag = "tag";
    internal const string CustomTag = "source_monitor458_down";
    internal const string SourceFailure = "Source remote monitor skipped wire publication or lost the received DOWN/options at disconnect";
}
