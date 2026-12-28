namespace Erlang;

internal static class SchedulerCpuBindingNames
{
    internal const string Bindings = "scheduler_bindings";
    internal const string Unbound = "unbound";
    internal const string NotSupported = "notsup";
    internal const string Default = "default_bind";
    internal const string Spread = "spread";
    internal const string ProcessorSpread = "processor_spread";
    internal const string ThreadSpread = "thread_spread";
    internal const string ThreadNoNodeProcessorSpread = "thread_no_node_processor_spread";
    internal const string NoNodeProcessorSpread = "no_node_processor_spread";
    internal const string NoNodeThreadSpread = "no_node_thread_spread";
    internal const string NoSpread = "no_spread";
}
