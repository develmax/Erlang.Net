namespace Erlang;

internal sealed class PreparedLoaderLease : IDisposable
{
    private PreparedLoaderOwner? owner;
    private readonly PreparedLoaderLeaseKind kind;

    internal PreparedLoaderLease(PreparedLoaderOwner owner, PreparedLoaderLeaseKind kind)
    {
        this.owner = owner;
        this.kind = kind;
    }

    internal PreparedLoaderLeaseKind Kind807 => kind;

    internal bool Owns807(PreparedLoaderOwner expected) => ReferenceEquals(Volatile.Read(ref owner), expected);

    public void Dispose() => Interlocked.Exchange(ref owner, null)?.Release807(kind);
}
