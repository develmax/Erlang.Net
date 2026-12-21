namespace Erlang;

// Actual allocation custody, distinct from short active-operation pins421.
internal sealed class CountersBackingLease(CountersArray array, CountersLeaseKind kind) : IDisposable
{
    private CountersArray? current = array;
    internal CountersArray Value => Volatile.Read(ref current) ?? throw new ObjectDisposedException(nameof(CountersBackingLease));
    internal CountersLeaseKind Kind { get; } = kind;

    internal bool IsFor596(CountersArray candidate) => ReferenceEquals(Volatile.Read(ref current), candidate);

    public void Dispose() => Interlocked.Exchange(ref current, null)?.ReleaseBacking596(Kind);
}
