namespace Erlang;

// erl_db_hash.c keeps an active slot count within physical segments. The
// shared directory uses the table's actual item count for resize decisions.
internal static class EtsHashSegments
{
    private const int ExtensionBuckets = 2048;
    private const int ResizeSteps = 5;
    private const int FreeBucketsPerReduction = 64;
    internal const int FreeSegmentCost = ExtensionBuckets / FreeBucketsPerReduction;

    internal static int Segment(int bucket)
        => bucket < EtsIndexNames.InitialBuckets
            ? 0 : 1 + (bucket - EtsIndexNames.InitialBuckets) / ExtensionBuckets;

    internal static int Count(int buckets) => Segment(buckets - 1) + 1;

    internal static int AfterChange(EtsPrimaryIndex? previous, int rows, bool fixedTable)
    {
        int active = previous?.BucketCount ?? EtsIndexNames.InitialBuckets;
        int delta = rows - (previous?.LiveRows.Length ?? 0);
        // Unfix purges tombstones without a resize. Neither a missed delete
        // nor overwriting a row invokes grow or shrink.
        if (fixedTable || delta == 0) return active;
        if (delta > 0)
        {
            if (rows <= active) return active;

            // Each new object can split at most five slots while catching
            // up after inserts made under fixation.
            return (int)Math.Min(rows, active + (long)delta * ResizeSteps);
        }

        // A successful erase or select-delete invokes shrink once. It joins
        // up to five slots and recomputes the limit when a segment empties.
        for (int step = 0; step < ResizeSteps; step++)
        {
            int segments = Count(active);
            if (segments <= 2) break;
            long retainedCapacity = EtsIndexNames.InitialBuckets + (long)(segments - 2) * ExtensionBuckets;
            if (rows >= retainedCapacity / 2) break;
            active--;
        }

        return active;
    }
}
