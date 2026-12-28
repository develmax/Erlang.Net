namespace Erlang;

// erl_db_hash.c frees whole segments, including a smaller first segment.
// Fixed tables mark buckets instead. erl_db_tree.c frees one node per step.
internal readonly struct EtsDeleteAllWork
{
    private const int MarkBucketsPerReduction = 8;
    private readonly long cost;
    private readonly bool tree;
    private readonly long[]? segments;

    internal EtsDeleteAllWork(ProcessContext context, EtsPrimaryIndex index, bool fixedTable)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context)) return;
        tree = index.Kind == EtsCoreTableKind.OrderedSet;
        if (tree)
        {
            cost = index.LiveRows.Length;

            return;
        }
        if (fixedTable)
        {
            // db_mark_all_deleted_hash advances the bucket first. There is
            // no decrement after reaching the last active slot.
            long advances = index.BucketCount - 1;
            cost = (advances + MarkBucketsPerReduction - 1) / MarkBucketsPerReduction;

            return;
        }

        int count = EtsHashSegments.Count(index.BucketCount);
        const int overhead = EtsHashSegments.FreeSegmentCost;
        cost = index.PhysicalRows.Count + (long)count * overhead;
        if (cost <= context.RemainingListTraversalReductions) return;

        // Retain only counts for the slow path. No payload can be accessed
        // once the old directory is retired.
        segments = new long[count];
        Array.Fill(segments, (long)overhead);
        for (int bucket = 0; bucket < index.BucketCount; bucket++)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            int segment = EtsHashSegments.Segment(bucket);
            foreach (var group in index.Buckets[bucket])
                segments[segment] += group.Deleted ? 1 : group.Rows.Length;
        }
    }

    internal async ValueTask Finish(ProcessContext context)
    {
        if (segments is not null)
        {
            long incurred = 0;
            for (int i = segments.Length - 1; i >= 0; i--)
            {
                incurred += segments[i];
                if (incurred <= context.RemainingListTraversalReductions) continue;
                await EtsScanWork.Pause(context, ProcessSchedulingLimits.CooperativeSlice);
                incurred = 0;
            }
            EtsScanWork.Charge(context, (int)incurred);

            return;
        }

        long remaining = cost;
        while (remaining > Math.Max(0, context.RemainingListTraversalReductions))
        {
            // The tree checks for a negative balance after freeing a node.
            remaining -= Math.Max(0, context.RemainingListTraversalReductions);
            if (tree) remaining--;
            await EtsScanWork.Pause(context, ProcessSchedulingLimits.CooperativeSlice);
        }
        EtsScanWork.Charge(context, (int)remaining);
    }
}
