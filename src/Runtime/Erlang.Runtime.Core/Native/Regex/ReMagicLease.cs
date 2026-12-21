namespace Erlang;

internal sealed class ReMagicLease(ReMagicBacking value, ReMagicLeaseKind kind) : IDisposable
{
    private ReMagicBacking? backing = value;

    internal bool Owns(ReMagicBacking expected) => ReferenceEquals(Volatile.Read(ref backing), expected);

    public void Dispose() => Interlocked.Exchange(ref backing, null)?.Release(kind);
}
