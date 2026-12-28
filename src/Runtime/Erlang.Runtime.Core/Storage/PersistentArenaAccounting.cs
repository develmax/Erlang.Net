namespace Erlang;

// Counts exact successful native allocation requests until the corresponding real free.
internal sealed partial class PersistentArenaAccounting(ProcessRuntime? runtime)
{
    // An unpublished pair or detached table has no VM allocation policy.
    internal PersistentArenaAccounting() : this(null)
    {
    }

    private readonly object gate = new();
    private long pairs, pairBytes, tables, tableBytes;
    private TaskCompletionSource? drained;
    private Exception? releaseFailure;
    private readonly Exception invalidRelease = new InvalidOperationException(PersistentArenaNames.Invalid);

    internal nint Allocate(PersistentAllocationKind kind, long bytes)
    {
        lock (gate)
        {
            if (bytes <= 0) throw new InvalidOperationException(PersistentArenaNames.Invalid);
            long count = checked((kind == PersistentAllocationKind.Pair ? pairs : tables) + 1);
            long extent = checked((kind == PersistentAllocationKind.Pair ? pairBytes : tableBytes) + bytes);
            TaskCompletionSource? nextDrain = pairs + tables == 0
                ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
            owned434.EnsureCapacity(checked(owned434.Count + 1));
            NativeBlockPool? blocks = kind == PersistentAllocationKind.Pair ? runtime?.LiteralBlocks : runtime?.LongLivedBlocks;
            nint pointer = NativeBlockPool.Allocate(
                blocks,
                (ulong)bytes,
                out var carrier,
                clear: false
            );
            try
            {
                owned434.Add(pointer, (kind, bytes, carrier));
            }
            catch
            {
                NativeBlockPool.Free(pointer, (ulong)bytes, carrier);
                throw;
            }
            if (nextDrain is not null) drained = nextDrain;
            if (kind == PersistentAllocationKind.Pair)
            {
                pairs = count;
                pairBytes = extent;
            }
            else
            {
                tables = count;
                tableBytes = extent;
            }

            return pointer;
        }
    }

    internal void Free(PersistentAllocationKind kind, nint pointer, long bytes)
    {
        lock (gate)
        {
            // Use the allocation record for release even on a mismatched request.
            // A missing pointer must never be mistaken for a dedicated allocation.
            if (!owned434.Remove(pointer, out var actual))
            {
                releaseFailure ??= invalidRelease;

                return;
            }
            bool valid = kind == actual.Kind && bytes == actual.Bytes;
            kind = actual.Kind;
            bytes = actual.Bytes;
            valid &= kind == PersistentAllocationKind.Pair
                ? pairs > 0 && pairBytes >= bytes : tables > 0 && tableBytes >= bytes;
            NativeBlockPool.Free(pointer, (ulong)bytes, actual.Carrier);
            if (kind == PersistentAllocationKind.Pair)
            {
                pairs--;
                pairBytes -= bytes;
            }
            else
            {
                tables--;
                tableBytes -= bytes;
            }
            if (!valid) releaseFailure ??= invalidRelease;
            if (pairs + tables == 0) drained?.TrySetResult();
        }
    }

    internal void ReportReleaseFailure(Exception failure)
        => Interlocked.CompareExchange(ref releaseFailure, failure, null);

    internal async Task WaitForReclamationAsync()
    {
        Task pending;
        lock (gate) pending = pairs + tables == 0 ? Task.CompletedTask : drained!.Task;
        await pending.ConfigureAwait(false);
        if (Volatile.Read(ref releaseFailure) is { } failure)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    internal PersistentArenaAllocationReport Snapshot()
    {
        lock (gate) return new(
            pairs,
            pairBytes,
            tables,
            tableBytes
        );
    }
}
