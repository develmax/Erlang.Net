namespace Erlang;

internal sealed record ErlDriverHostPending(
    ErlDriverHostOperation Operation,
    ulong Driver,
    ulong Port,
    ulong Actor,
    uint Command,
    bool SchedulerThread,
    TaskCompletionSource<ErlDriverHostFrame> Completion
)
{
    internal ErlDriverHostFrame? Reply;
}
