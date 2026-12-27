namespace Erlang;

public sealed partial class ProcessDictionary
{
    // BIF arguments already have an invocation root. A second checkpoint is
    // needed between publishing the new entry and rebuilding split lists.
    // Never enter the collector while holding the dictionary gate.
    private void CheckPutSpace(Term key, Term value, uint hash)
    {
        int words;
        lock (gate)
        {
            CheckOpen();
            if (data.TryGetValue(key, out var old) && ProcessTermHeap.IsDictionaryImmediate(value)
                && ProcessTermHeap.IsDictionaryImmediate(old))
                return;
            var bucket = usedSlots == 0 ? null : buckets[BucketIndex(hash, usedSlots)];
            words = 3;
            if (bucket is { Entries.Length: > 1 })
                words += 2;
            else if (bucket is not null && old is null)
                words += 4;
        }
        context.Runtime.CheckDictionaryHeap(context, words);
    }

    private void GrowAfterPut()
    {
        int needed = 0;
        lock (gate)
        {
            CheckOpen();
            int steps = GrowthSteps();
            if (steps == 0) return;
            for (int i = 0; i < steps; i++)
            {
                int range = usedSlots + i;
                int position = range - HomeSize(range);
                if (buckets[position] is { Entries.Length: > 1 } bucket)
                    needed = checked(needed + 2 * bucket.Entries.Length);
            }
            if (needed == 0)
            {
                Grow(steps);

                return;
            }
        }
        context.Runtime.CheckDictionaryHeap(context, needed);
        // Recheck the split plan if a host writer intervened.
        lock (gate)
        {
            CheckOpen();
            Grow(GrowthSteps());
        }
    }
}
