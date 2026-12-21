namespace Erlang;

internal sealed class BinaryProgramLease(BinaryProgramBacking owner, BinaryProgramLeaseKind kind) : IDisposable
{
    private BinaryProgramBacking? backing = owner;

    internal bool Owns598(BinaryProgramBacking expected) => ReferenceEquals(Volatile.Read(ref backing), expected);

    public void Dispose() => Interlocked.Exchange(ref backing, null)?.Release598(kind);
}
