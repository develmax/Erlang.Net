namespace Erlang;

// Queue operations are serialized by DirtyNativeOwner.gate. IO workers share
// a semaphore. CPU workers wait on that gate for both work and online changes.
internal sealed class DirtyNativeQueue
{
    private int members;
    internal LinkedList<DirtyNativeInvocation> Items { get; } = new();
    internal SemaphoreSlim Signal { get; } = new(0);

    internal void AddMember() => Interlocked.Increment(ref members);

    internal void RemoveMember()
    {
        if (Interlocked.Decrement(ref members) == 0)
            Signal.Dispose();
    }
}
