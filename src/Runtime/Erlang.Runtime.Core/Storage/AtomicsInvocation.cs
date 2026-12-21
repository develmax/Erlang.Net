namespace Erlang;

internal sealed class AtomicsInvocation(RuntimeAtomicsOwner owner) : IDisposable
{
    private RuntimeAtomicsOwner? current = owner;

    public void Dispose() => Interlocked.Exchange(ref current, null)?.Leave();
}
