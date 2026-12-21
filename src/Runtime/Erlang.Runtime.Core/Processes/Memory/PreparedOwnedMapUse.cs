namespace Erlang;

internal sealed class PreparedOwnedMapUse(PreparedOwnedMap owner) : IDisposable
{
    private PreparedOwnedMap? current = owner;

    internal bool IsFor517(PreparedOwnedMap owner) => ReferenceEquals(Volatile.Read(ref current), owner);

    public void Dispose() => Interlocked.Exchange(ref current, null)?.LeaveUse517();
}
