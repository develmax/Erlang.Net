namespace Erlang;

internal sealed class CountersInvocation(RuntimeCountersOwner owner) : IDisposable
{
    private RuntimeCountersOwner? current = owner;

    public void Dispose() => Interlocked.Exchange(ref current, null)?.Leave();
}
