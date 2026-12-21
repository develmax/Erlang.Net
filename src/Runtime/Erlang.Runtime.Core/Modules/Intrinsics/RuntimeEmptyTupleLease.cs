namespace Erlang;

internal sealed class RuntimeEmptyTupleLease(RuntimeEmptyTupleDomain domain) : IDisposable
{
    private int disposed;
    internal bool IsDisposed => Volatile.Read(ref disposed) != 0;
    internal RuntimeEmptyTupleDomain Domain => domain;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0) domain.Release803(this);
    }
}
