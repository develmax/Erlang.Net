namespace Erlang.Tests;

internal static class SeqTraceManagedTestNames
{
    private const string Prefix = "runtime/seq-trace-managed/";
    internal const string Selection = Prefix + "selection-and-source";
    internal const string Tokens = Prefix + "token-roundtrip-all-flags";
    internal const string Info = Prefix + "process-info-token-ownership";
    internal const string Errors = Prefix + "error-frames-and-partial-write";
    internal const string Events = Prefix + "local-tracer-and-label-filter";
    internal const string DefaultTracer = Prefix + "default-module-identity-and-retirement";
    internal const string Failure = "Managed seq_trace contract failed";
    internal const string Label = "traced_label";
    internal const string Invalid = "invalid";
    internal const string MissingModule = "missing_seq_module";
    internal const string SourceFile = "seq_trace.erl";
    internal const string Decode = "decode_flags";
    internal const string Write = "set_token2";
    internal const int AllFlags = 63;
    internal const int WideBit = 100;
    internal static readonly (string Name, int Arity)[] Exports =
    [
        ("set_token", 1), ("set_token", 2), ("get_token", 0), ("get_token", 1),
        ("print", 1), ("print", 2), ("reset_trace", 0), ("set_system_tracer", 1), ("get_system_tracer", 0)
    ];
}
