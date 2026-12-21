namespace Erlang;

internal sealed class HamtIndexRead : IDisposable
{
    private HamtIndexOwner? owner;
    internal HamtIndex Index { get; }

    internal HamtIndexRead(HamtIndexOwner owner, HamtIndex index)
    {
        this.owner = owner;
        Index = index;
    }

    public void Dispose() => Interlocked.Exchange(ref owner, null)?.Release();
}
