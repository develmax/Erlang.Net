namespace Erlang;

internal sealed class ErlDriverPortReadLease : IDisposable
{
    private ErlDriverPort? port;

    internal ErlDriverPortReadLease(ErlDriverPort port) => this.port = port;

    internal ErlDriverPort Port => port ?? throw new ObjectDisposedException(nameof(ErlDriverPortReadLease));

    public void Dispose() => Interlocked.Exchange(ref port, null)?.ReleaseService();
}
