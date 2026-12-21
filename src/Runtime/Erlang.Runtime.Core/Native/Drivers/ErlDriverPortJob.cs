namespace Erlang;

internal sealed class ErlDriverPortJob
{
    internal ErlDriverPortJob(
        ulong identity,
        ErlDriverPortIdentity port,
        ErlDriverPortTaskKind kind,
        Func<bool, bool> invoke,
        Action? drop
    )
    {
        Identity = identity;
        Port = port;
        Kind = kind;
        Invoke = invoke;
        Drop = drop;
    }

    internal ulong Identity { get; }
    internal ErlDriverPortIdentity Port { get; }
    internal ErlDriverPortTaskKind Kind { get; }
    internal Func<bool, bool> Invoke { get; }
    internal Action? Drop { get; }
    internal TaskCompletionSource Start { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource InvocationDone { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Invoked;
    internal bool Canceled;
    internal bool Dropped;
}
