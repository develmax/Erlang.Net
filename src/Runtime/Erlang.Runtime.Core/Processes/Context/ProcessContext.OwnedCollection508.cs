namespace Erlang;

public sealed partial class ProcessContext
{
    // Public garbage_collect reaches this safe point for admitted guest actors.
    // Never-admitted opaque Host contexts retain their separate CLR collector.
    internal ProcessTermCollection CollectOwnedGeneration508(bool requestedMajor)
        => CollectWithPromotion(requestedMajor, 0);

    internal ProcessTermCollection CollectWithPromotion(bool requestedMajor, ulong nextOld)
    {
        if (!VmStorageBackingEnabled || !RuntimeActorExecutionTurn.IsOwnedBy(this))
            throw new InvalidOperationException(ResourcePolicyNames.PilotRequired);

        Runtime.MaterializePendingSequenceTraceToken(this);
        var result = TermHeap506.CollectWithPromotion(requestedMajor, GarbageCollectionPolicy.Threshold, nextOld);
        Runtime.ImportOnHeapMessagesAfterCollection(this);

        return result;
    }
}
