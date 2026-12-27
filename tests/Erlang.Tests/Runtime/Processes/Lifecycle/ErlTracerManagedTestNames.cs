namespace Erlang.Tests;

internal static class ErlTracerManagedTestNames
{
    private const string Prefix = "runtime/erl-tracer-managed/";
    internal const string Selection = Prefix + "explicit-preload-and-metadata";
    internal const string Errors = Prefix + "callback-clauses-and-reload";
    internal const string Routing = Prefix + "live-self-dead-and-foreign";
    internal const string Queue = Prefix + "detached-fragments-and-queue-modes";
    internal const string Stamps = Prefix + "timestamp-order-and-invalid-mode";
    internal const string Ports = Prefix + "ram-port-etf-size-and-close";
    internal const string Sequential = Prefix + "seq-trace-tuple-and-print";
    internal const string Failure = "Unexpected managed erl_tracer callback result.";
    internal const string Unknown = "unknown";
    internal const string Event = "event";
    internal const string Tracee = "tracee";
    internal const string Protocol = "message";
    internal const string RemoteNode = "remote@invalid";
    internal const int Label = 73;
    internal const int PayloadLength = 1024;
    internal const int CallbackCount = 18;
    internal const int OptionalCount = 14;
    internal static readonly (string Name, int Arity)[] Exports =
    [
        ("enabled", 3), ("trace", 5), ("behaviour_info", 1), ("module_info", 0), ("module_info", 1), ("on_load", 0)
    ];
}
