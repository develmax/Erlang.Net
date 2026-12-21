namespace Erlang;

internal sealed class ErlDriverThreadObservation(ulong id, ErlDriverImageLease lease)
{
    internal ulong Id { get; } = id;
    internal ErlDriverImageLease Lease { get; } = lease;
    internal ErlDriverThreadWait? Thread;
    internal RegisteredWaitHandle? Registration;
    internal bool Completing;
}
