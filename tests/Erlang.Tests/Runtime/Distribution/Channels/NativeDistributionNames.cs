namespace Erlang.Tests;

internal static class NativeDistributionNames
{
    internal const string Test = "runtime/distribution457/native-raw-input-and-output-wake-boundaries";
    internal const string Failure = "Native distribution input/wakeup boundary failed";
    internal const string WakeType = "Erlang.DistributionOutputWake";
    internal const string InputType = "Erlang.NativeDistributionInput";
    internal const string OutputType = "Erlang.ErlDriverOutput";
    internal const string KindType = "Erlang.ErlDriverOutputKind";
    internal const string Capture = "CaptureBeforeQueueCheck", Wake = "Wake", Copy = "Copy";
    internal const string Bytes = "Bytes", Vector = "Vector", Invalid = "-1";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
}
