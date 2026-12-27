namespace Erlang.Tests;

internal static class LocalTraceNames
{
    internal const string Test = "runtime/local-trace-private-beam-call-tail-return-and-named-session";
    internal const string GenerationTest = "runtime/local-trace-reload-same-and-changed-image-exception";
    internal const string ManagedTest = "runtime/local-trace-managed-only-callback-without-beam";
    internal const string Failure = "The local trace event, image or query differs from the selected target.";
    internal const string Local = "local";
    internal const string Loop = "loop";
    internal const string ReturnTrace = "return_trace";
    internal const string ExceptionTrace = "exception_trace";
    internal const string Invalid = "invalid";
    internal const string First = "first";
    internal const string Second = "second";
    internal const string Legacy = "legacy";
    internal const string Default = "default";
    internal const string Length = "length";
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);
}
