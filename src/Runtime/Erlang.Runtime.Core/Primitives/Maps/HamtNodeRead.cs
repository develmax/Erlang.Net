namespace Erlang;

// A real index-owner reader: logical VM close joins outstanding standalone
// cursor preparation exactly as it joins whole-map preparations.
internal sealed class HamtNodeRead(HamtIndexOwner owner) : IDisposable
{
    private HamtIndexOwner? current = owner;

    public void Dispose() => Interlocked.Exchange(ref current, null)?.Release();
}
