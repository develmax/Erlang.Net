namespace Erlang;

public sealed partial class ProcessContext
{
    // Public garbage_collect reaches this safe point for admitted guest actors.
    // Never-admitted opaque Host contexts retain their separate CLR collector.
    internal ProcessTermCollection CollectOwnedGeneration508(bool requestedMajor)
        => CollectWithPromotion(requestedMajor, 0);

    internal ProcessTermCollection CollectWithPromotion(bool requestedMajor, ulong nextOld)
        => CollectProcessHeap(requestedMajor, nextOld, 0);

    internal ProcessTermCollection CollectProcessHeap(bool requestedMajor, ulong nextOld, ulong requestedWords)
    {
        if (!VmStorageBackingEnabled || !RuntimeActorExecutionTurn.IsOwnedBy(this))
            throw new InvalidOperationException(ResourcePolicyNames.PilotRequired);

        Runtime.MaterializePendingSequenceTraceToken(this);
        ulong arenaLimit = ulong.MaxValue;
        if (MaximumHeap is { Size: > 0 } limit)
        {
            ulong outside = (ulong)(OwnedWords504.Snapshot.ReservedWords + Mailbox.FragmentCapacityWords());
            if (limit.Shared == true) outside += SharedBinaryWords;
            arenaLimit = limit.Size - Math.Min(limit.Size, outside);
        }
        var result = TermHeap506.CollectArena(
            requestedMajor,
            GarbageCollectionPolicy.Threshold,
            nextOld,
            arenaLimit,
            (requestedWords, Volatile.Read(ref beamContinuations))
        );
        Runtime.ImportOnHeapMessagesAfterCollection(this);

        return result;
    }
}
