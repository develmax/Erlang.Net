namespace Erlang;

// Actual allocation custody, distinct from short active-operation pins413.
internal sealed class AtomicsBackingLease(AtomicsArray array, AtomicsLeaseKind kind) : IDisposable
{
    private AtomicsArray? current = array;
    internal AtomicsArray Value => Volatile.Read(ref current) ?? throw new ObjectDisposedException(nameof(AtomicsBackingLease));
    internal AtomicsLeaseKind Kind { get; } = kind;

    internal bool IsFor586(AtomicsArray candidate) => ReferenceEquals(Volatile.Read(ref current), candidate);

    public void Dispose() => Interlocked.Exchange(ref current, null)?.ReleaseBacking586(Kind);
}
