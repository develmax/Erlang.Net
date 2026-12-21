namespace Erlang;

// CLR finalization is authority for an escaped HOST wrapper only, never guest GC.
internal sealed class ReMagicHost : IDisposable
{
    private ReMagicLease? lease;

    internal ReMagicHost(ReMagicBacking backing) => lease = backing.Retain(ReMagicLeaseKind.Host);

    internal bool Owns(ReMagicBacking backing) => Volatile.Read(ref lease)?.Owns(backing) == true;

    public void Dispose()
    {
        Interlocked.Exchange(ref lease, null)?.Dispose();
        GC.SuppressFinalize(this);
    }

    ~ReMagicHost()
    {
        try
        {
            Dispose();
        }
        catch { /* Owner/global retirement retains and reports failed custody. */ }
    }
}
