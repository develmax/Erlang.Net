namespace Erlang;

public sealed partial class ProcessContext
{
    // Public garbage_collect reaches this safe point for admitted guest actors.
    // Never-admitted opaque Host contexts retain their separate CLR collector.
    internal ProcessTermCollection CollectOwnedGeneration508(bool requestedMajor)
        => CollectWithPromotion(requestedMajor, 0);

    internal ProcessTermCollection CollectWithPromotion(bool requestedMajor, ulong nextOld)
        => CollectProcessHeap(requestedMajor, nextOld, 0);

    internal ProcessTermCollection CollectProcessHeap(
        bool requestedMajor,
        ulong nextOld,
        ulong requestedWords,
        bool hibernate = false,
        bool keepFrames = false,
        long liveFragmentsAfter = long.MaxValue
    )
    {
        if (!VmStorageBackingEnabled || !RuntimeActorExecutionTurn.IsOwnedBy(this))
            throw new InvalidOperationException(ResourcePolicyNames.PilotRequired);

        Runtime.MaterializePendingSequenceTraceToken(this);
        ulong arenaLimit = ulong.MaxValue;
        ulong outside = 0;
        if (MaximumHeap is { Size: > 0 } limit)
        {
            outside = (ulong)(OwnedWords504.Snapshot.ReservedWords + Mailbox.FragmentCapacityWords());
            if (limit.Shared == true) outside += SharedBinaryWords;
            arenaLimit = limit.Size - Math.Min(limit.Size, outside);
        }
        bool resuming = !hibernate && arenaLimit != ulong.MaxValue && TermHeap506.Hibernated;
        var result = TermHeap506.CollectArenaWithFrames(
            requestedMajor,
            GarbageCollectionPolicy.Threshold,
            nextOld,
            arenaLimit,
            (requestedWords, Volatile.Read(ref beamContinuations), hibernate),
            keepFrames,
            liveFragmentsAfter,
            !hibernate && !resuming && arenaLimit != ulong.MaxValue && ExplicitHeapWarning
                && MaximumHeap.Kill is false && outside < ProcessTermNames.LastFibonacciSlabWords
                ? ProcessTermNames.LastFibonacciSlabWords - outside : 0
        );
        if (resuming)
            TermHeap506.RestoreResumedMinimum(
                arenaLimit,
                result.Major ? 0 : nextOld,
                ExplicitHeapWarning && MaximumHeap.Kill is false,
                outside
            );
        Runtime.ImportOnHeapMessagesAfterCollection(this);

        return result;
    }
}
