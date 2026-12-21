namespace Erlang;

internal sealed class CountersArrayLease(CountersArray array) : IDisposable
{
    private CountersArray? current = array;
    internal CountersArray Value => current ?? throw new ObjectDisposedException(nameof(CountersArrayLease));

    public void Dispose() => Interlocked.Exchange(ref current, null)?.Release();
}
