namespace Erlang;

internal sealed class PersistentArenaRoots(PersistentArenaRoot[] roots) : IDisposable
{
    private PersistentArenaRoot[]? owned = roots;
    // Failure storage is staged before any native allocation/ownership transfer.
    private readonly List<Exception> failures = new(roots.Length);
    internal int Count => (Volatile.Read(ref owned) ?? throw new ObjectDisposedException(PersistentArenaNames.Closed)).Length;

    internal PersistentArenaRoot Get(int index)
    {
        var current = Volatile.Read(ref owned) ?? throw new ObjectDisposedException(PersistentArenaNames.Closed);
        if ((uint)index >= (uint)current.Length) throw new InvalidDataException(PersistentArenaNames.Invalid);

        return current[index];
    }

    public void Dispose()
    {
        var retired = Interlocked.Exchange(ref owned, null);
        if (retired is null) return;
        // Genuine epoch leases require deterministic release, O(offheap roots).
        // A failed lease cannot starve later releases. SafeHandle records failure.
        foreach (var root in retired)
            try
            {
                root.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        if (failures.Count != 0) throw new AggregateException(failures);
    }
}
