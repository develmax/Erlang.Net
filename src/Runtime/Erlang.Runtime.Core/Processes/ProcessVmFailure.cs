namespace Erlang;

internal sealed class ProcessVmFailure(ProcessContext context, RuntimeProcessPayload origin) : Exception
{
    internal ProcessRuntime Runtime641 { get; } = context.Runtime;
    internal Pid Process641 { get; } = context.Self;
    internal RuntimeProcessPayload Origin641 { get; } = origin;
    internal Exception? Teardown641 { get; set; }
}
