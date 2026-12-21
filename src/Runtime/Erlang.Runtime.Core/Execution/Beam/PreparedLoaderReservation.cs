namespace Erlang;

internal sealed class PreparedLoaderReservation : IDisposable
{
    private PreparedLoaderLease? lease;
    internal PreparedLoaderOwner Owner807 { get; }

    internal PreparedLoaderReservation(PreparedLoaderOwner owner, PreparedLoaderLease lease)
    {
        if (lease.Kind807 != PreparedLoaderLeaseKind.Operation || !lease.Owns807(owner))
            throw new InvalidOperationException(PreparedLoaderNames.Invalid);
        Owner807 = owner;
        this.lease = lease;
    }

    internal PreparedBeamImage Image807
        => Owner807.ReadImage807(Volatile.Read(ref lease) ?? throw new ObjectDisposedException(PreparedLoaderNames.Closed));

    public void Dispose() => Interlocked.Exchange(ref lease, null)?.Dispose();
}
