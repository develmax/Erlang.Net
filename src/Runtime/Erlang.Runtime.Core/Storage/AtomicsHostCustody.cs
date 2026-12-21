namespace Erlang;

// Only an EXPORTED HOST WRAPPER retains this carrier. Never put it in the
// canonical registry Entry or guest backing object, where stale CLR wrappers
// would accidentally keep a guest allocation alive after real guest GC.
internal sealed class AtomicsHostCustody : IDisposable
{
    private AtomicsBackingLease? retained;

    internal AtomicsHostCustody(AtomicsGuestRoot root) => retained = root.Array.RetainBacking586(AtomicsLeaseKind.Host);

    internal bool Owns586(AtomicsGuestRoot root) => Volatile.Read(ref retained)?.IsFor586(root.Array) == true;

    ~AtomicsHostCustody()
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
