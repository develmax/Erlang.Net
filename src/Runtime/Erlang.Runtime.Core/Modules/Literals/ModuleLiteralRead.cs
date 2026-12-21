namespace Erlang;

internal sealed class ModuleLiteralRead(ModuleLiteralDomain domain) : IDisposable
{
    private ModuleLiteralDomain? owner = domain;

    public void Dispose() => Interlocked.Exchange(ref owner, null)?.ReleaseReader800();
}
