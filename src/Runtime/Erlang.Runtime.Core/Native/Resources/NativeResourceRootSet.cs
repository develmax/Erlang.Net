namespace Erlang;

internal sealed class NativeResourceRootSet(IDisposable[] leases) : IDisposable
{
    private IDisposable[]? owned = leases;
    private readonly List<Exception> failures = new(leases.Length);

    // Only called while a real mailbox operation protects this set's owner.
    internal PreparedLoaderLease? FindPreparedGuest807(PreparedLoaderOwner owner)
    {
        foreach (IDisposable leaf in Volatile.Read(ref owned) ?? [])
        {
            if (leaf is PreparedLoaderLease prepared
                && prepared.Kind807 == PreparedLoaderLeaseKind.Guest && prepared.Owns807(owner)) return prepared;
            if (leaf is NativeResourceRootSet nested && nested.FindPreparedGuest807(owner) is { } found) return found;
        }

        return null;
    }

    public void Dispose() => DisposeCore593(false);

    internal void DisposeGuestGc593() => DisposeCore593(true);

    private void DisposeCore593(bool guestGc)
    {
        IDisposable[]? retired = Interlocked.Exchange(ref owned, null);
        if (retired is null) return;
        foreach (IDisposable lease in retired)
            try
            {
                if (guestGc) NativeResourceRoots.DisposeGuestGraph593(lease);
                else lease.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        if (failures.Count != 0) throw new AggregateException(failures);
    }
}
