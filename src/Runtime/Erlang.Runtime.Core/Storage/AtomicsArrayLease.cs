namespace Erlang;

internal sealed class AtomicsArrayLease(AtomicsArray array) : IDisposable
{
    private AtomicsArray? current = array;
    internal AtomicsArray Value => current ?? throw new ObjectDisposedException(nameof(AtomicsArrayLease));

    public void Dispose() => Interlocked.Exchange(ref current, null)?.Release();
}
