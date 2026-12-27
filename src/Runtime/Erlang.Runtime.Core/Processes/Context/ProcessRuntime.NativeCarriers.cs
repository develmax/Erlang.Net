namespace Erlang;

public sealed partial class ProcessRuntime
{
    private NativeBlockPool? standardBlocks;
    private NativeBlockPool? literalBlocks;
    private NativeBlockPool? longLivedBlocks;

    internal NativeBlockPool? StandardBlocks => Volatile.Read(ref standardBlocks);
    internal NativeBlockPool? LiteralBlocks => Volatile.Read(ref literalBlocks);
    internal NativeBlockPool? LongLivedBlocks => Volatile.Read(ref longLivedBlocks);

    internal bool SetBlockThreshold(string allocator, ulong bytes)
    {
        switch (allocator)
        {
            case AllocatorBackendNames.Ets:
                EtsFoundation.SetSingleBlockThreshold(bytes);

                return true;
            case AllocatorBackendNames.Standard:
                lock (gate)
                {
                    Activate(ref standardBlocks, bytes);
                    atomics413.Blocks = StandardBlocks;
                    if (counters421 is not null)
                        counters421.Blocks = StandardBlocks;
                }

                return true;
            case AllocatorBackendNames.Literal:
                Activate(ref literalBlocks, bytes);

                return true;
            case AllocatorBackendNames.LongLived:
                Activate(ref longLivedBlocks, bytes);

                return true;
            default:
                return false;
        }
    }

    private static void Activate(ref NativeBlockPool? slot, ulong bytes)
    {
        NativeBlockPool? pool = Volatile.Read(ref slot);
        if (pool is null)
            pool = Interlocked.CompareExchange(ref slot, new NativeBlockPool(bytes), null);
        pool?.SetThreshold(bytes);
    }
}
