namespace Erlang;

internal sealed unsafe class BinaryScratchWords : IDisposable
{
    private nint memory;
    private readonly long count;

    private readonly NativeAllocationArena storage;

    internal BinaryScratchWords(NativeAllocationArena storage, long count)
    {
        if (count <= 0 || (ulong)count > (ulong)nint.MaxValue / (ulong)sizeof(nint))
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        this.count = count;
        this.storage = storage;
        memory = storage.Allocate(AllocatorGatherNames.ScratchType, checked((ulong)count * (ulong)sizeof(nint)));
    }

    internal nint Read598(long index) => Cell598(index)[0];

    internal void Write598(long index, nint value) => Cell598(index)[0] = value;

    private nint* Cell598(long index)
    {
        if (memory == 0) throw new ObjectDisposedException(nameof(BinaryScratchWords));
        if ((ulong)index >= (ulong)count) throw new ArgumentOutOfRangeException(nameof(index));

        return (nint*)memory + index;
    }

    public void Dispose()
    {
        nint selected = Interlocked.Exchange(ref memory, 0);
        if (selected != 0) storage.Release(selected);
    }
}
