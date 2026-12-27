namespace Erlang.Tests;

internal static class SequenceTraceResetTestNames
{
    internal const string Prefix = "runtime/sequence-trace-reset/";
    internal const string State = Prefix + "all-actors-serial-and-tracer";
    internal const string Delivery = Prefix + "queue-placements-and-priority-alias";
    internal const string Borrow = Prefix + "live-borrows-and-real-collection";
    internal const string InFlight = Prefix + "receive-selection-and-commit";
    internal const string Pending = Prefix + "pending-backing-and-distribution";
    internal const string Label = "trace_label";
    internal const string Message = "trace_payload";
    internal const string Failed = "Sequential tracing reset changed a payload or retained a token.";
    internal const int LastCount = 5;
    internal const int Serial = 7;
}
