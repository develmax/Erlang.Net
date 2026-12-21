namespace Erlang;

internal sealed class RuntimeEmptyTupleRead(RuntimeEmptyTupleDomain domain) : IDisposable
{
    private RuntimeEmptyTupleDomain? owner = domain;

    public void Dispose() => Interlocked.Exchange(ref owner, null)?.ReleaseRead803();
}
