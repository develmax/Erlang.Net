namespace Erlang;

internal sealed class PreparedLoaderHost : IDisposable
{
    private PreparedLoaderLease? lease;

    internal PreparedLoaderHost(PreparedLoaderOwner owner)
        => lease = owner.Retain807(PreparedLoaderLeaseKind.Host);

    internal bool Owns807(PreparedLoaderOwner owner) => Volatile.Read(ref lease)?.Owns807(owner) == true;

    internal PreparedBeamImage ReadImage807(PreparedLoaderOwner owner)
        => owner.ReadImage807(Volatile.Read(ref lease) ?? throw new ObjectDisposedException(PreparedLoaderNames.Closed));

    public void Dispose()
    {
        Interlocked.Exchange(ref lease, null)?.Dispose();
        GC.SuppressFinalize(this);
    }

    ~PreparedLoaderHost()
    {
        // Secondary Host adapter cleanup only. Guest lifetimes are owned by
        // physical headers/graph leases and never wait for this finalizer.
        try
        {
            Dispose();
        }
        catch { /* The actual owner records asynchronous cleanup failures. */ }
    }
}
