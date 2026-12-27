namespace Erlang;

public sealed partial class ProcessRuntime
{
    private readonly SingleBlockThreshold driverThreshold = new();
    private NativeBlockPool? standardBlocks;
    private NativeBlockPool? literalBlocks;
    private NativeBlockPool? longLivedBlocks;

    internal NativeAllocationArena TemporaryStorage { get; } = new(AllocatorBackendNames.Temporary);
    internal NativeAllocationArena ShortLivedStorage { get; } = new(AllocatorBackendNames.ShortLived);
    internal NativeAllocationArena FixedSizeStorage { get; } = new(AllocatorBackendNames.FixedSize);
    internal NativeAllocationArena BinaryStorage { get; } = new(AllocatorBackendNames.Binary);
    internal NativeAllocationArena HeapStorage { get; } = new(AllocatorBackendNames.ProcessHeap);
    internal NativeBlockPool? StandardBlocks => Volatile.Read(ref standardBlocks);
    internal NativeBlockPool? LiteralBlocks => Volatile.Read(ref literalBlocks);
    internal NativeBlockPool? LongLivedBlocks => Volatile.Read(ref longLivedBlocks);

    internal bool SetBlockThreshold(string allocator, ulong bytes)
    {
        switch (allocator)
        {
            case AllocatorBackendNames.Temporary:
                TemporaryStorage.Activate(bytes);

                return true;
            case AllocatorBackendNames.ShortLived:
                ShortLivedStorage.Activate(bytes);

                return true;
            case AllocatorBackendNames.FixedSize:
                FixedSizeStorage.Activate(bytes);

                return true;
            case AllocatorBackendNames.Ets:
                EtsFoundation.SetSingleBlockThreshold(bytes);

                return true;
            case AllocatorBackendNames.Binary:
                lock (gate)
                {
                    if (driverFrontend422 is not null || driverFrontendInstalling422 is not null)
                        return false;
                    BinaryStorage.Activate(bytes);
                }

                return true;
            case AllocatorBackendNames.ProcessHeap:
                HeapStorage.Activate(bytes);

                return true;
            case AllocatorBackendNames.Driver:
                lock (gate)
                {
                    if (driverFrontend422 is not null || driverFrontendInstalling422 is not null)
                        return false;
                    driverThreshold.Bytes = bytes;
                }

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
