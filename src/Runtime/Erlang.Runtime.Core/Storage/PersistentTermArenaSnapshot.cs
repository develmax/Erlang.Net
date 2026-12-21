namespace Erlang;

// Retained internal HOST diagnostics retain a real table/pair read lease.
internal sealed class PersistentTermArenaSnapshot(PersistentTableRead read) : IDisposable
{
    private PersistentTableRead? owned = read;

    internal TupleTerm?[] Materialize(CancellationToken cancellation)
    {
        var current = Volatile.Read(ref owned) ?? throw new ObjectDisposedException(PersistentTermNativeNames.Closed);

        return AtomicsHostAggregate.Publish(transaction =>
            current.PairsSelected594(cancellation, transaction).Cast<TupleTerm?>().ToArray());
    }

    public void Dispose() => Interlocked.Exchange(ref owned, null)?.Dispose();
}
