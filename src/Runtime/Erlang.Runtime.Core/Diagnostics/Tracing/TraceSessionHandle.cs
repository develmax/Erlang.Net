namespace Erlang;

internal sealed class TraceSessionHandle(ProcessTracing root, TraceSessionState state)
{
    internal ProcessTracing Root { get; } = root;
    internal TraceSessionState State { get; } = state;

    ~TraceSessionHandle() => Root.ReleaseTraceSession425(State);
}
