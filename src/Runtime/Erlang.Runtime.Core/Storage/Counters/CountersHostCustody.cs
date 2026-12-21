namespace Erlang;

// Only an EXPORTED HOST WRAPPER retains this carrier. Never put it in the
// canonical registry Entry or guest backing object, where stale CLR wrappers
// would accidentally keep a guest allocation alive after real guest GC.
internal sealed class CountersHostCustody : IDisposable
{
    private CountersBackingLease? retained;

    internal CountersHostCustody(CountersGuestRoot root) => retained = root.Array.RetainBacking596(CountersLeaseKind.Host);

    internal bool Owns596(CountersGuestRoot root) => Volatile.Read(ref retained)?.IsFor596(root.Array) == true;

    ~CountersHostCustody()
    {
        try
        {
            Dispose();
        }
        catch { /* owner physical retirement records/joins failures */ }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref retained, null)?.Dispose();
        GC.SuppressFinalize(this);
    }
}
