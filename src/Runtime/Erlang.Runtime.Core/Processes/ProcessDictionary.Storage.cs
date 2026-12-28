namespace Erlang;

public sealed partial class ProcessDictionary
{
    // erl_process_dict.c grows the hash range in steps. The backing array can
    // be larger than that range, and erase(Key) can retain an empty dictionary.
    private const int InitialSlots = 8;
    private const int SmallestArrayClass = 10;
    private const int MaximumHash = 1342177280;
    private const int GrowthStepMask = 15;
    private int usedSlots;
    private int arraySize;

    internal long StorageWords
    {
        get
        {
            lock (gate)
                return arraySize == 0 ? 0 : (long)arraySize + ProcessMemoryLayout.DictionaryHeaderWords;
        }
    }

    private static int ArraySizeFor(int needed)
    {
        if (needed <= SmallestArrayClass)
            return needed;
        int size = SmallestArrayClass;
        while (size < needed)
            size *= 2;

        return size;
    }

    private int GrowthSteps()
    {
        if (usedSlots == 0 || usedSlots > data.Count)
            return 0;
        int steps = Math.Max(1, (usedSlots / 4) & GrowthStepMask);

        return MaximumHash - steps <= usedSlots ? 0 : steps;
    }

    private void ResizeHostStorage(bool added)
    {
        if (added)
        {
            if (usedSlots == 0) usedSlots = InitialSlots;
            usedSlots += GrowthSteps();
            if (usedSlots > arraySize)
                arraySize = ArraySizeFor(usedSlots);
        }
        else if (usedSlots > InitialSlots && usedSlots / 2 > data.Count)
        {
            usedSlots = Math.Max(InitialSlots, usedSlots - (int)((long)usedSlots * 3 / 10));
            if (usedSlots <= arraySize / 4)
                arraySize = ArraySizeFor(usedSlots * 3 / 2);
        }
    }

    private void RollBackEntry(Term key)
    {
        if (slots.Remove(key, out var removed) && usedSlots > 0)
        {
            int index = BucketIndex(removed.Hash, usedSlots);
            if (buckets[index] is { } bucket && bucket.Entries.Any(entry => entry.PairSlot == removed.Value))
                ReplaceBucket(index, BuildBucket(bucket.Entries.Where(entry => entry.PairSlot != removed.Value).ToArray()));
        }
        data.Remove(key);
    }

    private void EntryAdded(Entry entry, bool deferGrowth = false)
    {
        if (usedSlots == 0)
        {
            usedSlots = InitialSlots;
            arraySize = ArraySizeFor(usedSlots);
            buckets = new Bucket?[arraySize];
        }
        InsertBucket(entry);
        if (!deferGrowth)
            Grow(GrowthSteps());
    }

    private void Grow(int steps)
    {
        int range = usedSlots + steps;
        if (range > arraySize)
        {
            int size = ArraySizeFor(range);
            Array.Resize(ref buckets, size);
            arraySize = size;
        }
        while (usedSlots < range)
        {
            int low = usedSlots - HomeSize(usedSlots);
            if (buckets[low] is { Entries: var entries })
            {
                if (entries.Length == 1)
                {
                    if (BucketIndex(entries[0].Hash, usedSlots + 1) != low)
                    {
                        buckets[usedSlots] = buckets[low];
                        buckets[low] = null;
                    }
                }
                else
                {
                    var left = new List<Entry>();
                    var right = new List<Entry>();
                    for (int i = entries.Length - 1; i >= 0; i--)
                        (BucketIndex(entries[i].Hash, usedSlots + 1) == low ? left : right).Add(entries[i]);
                    var first = BuildBucket(left.ToArray(), splitting: true);
                    try
                    {
                        buckets[usedSlots] = BuildBucket(right.ToArray(), splitting: true);
                    }
                    catch
                    {
                        if (first is not null) ReleaseBucketRoot(first.Root);
                        throw;
                    }
                    ReplaceBucket(low, first);
                }
            }
            usedSlots++;
        }
    }

    private void EntryRemoved()
    {
        if (usedSlots <= InitialSlots || usedSlots / 2 <= data.Count)
            return;
        int target = Math.Max(InitialSlots, usedSlots - (int)((long)usedSlots * 3 / 10));
        while (usedSlots > target)
        {
            int high = usedSlots - 1;
            int low = high - HomeSize(high);
            if (buckets[high] is { } upper)
            {
                if (buckets[low] is not { } lower)
                {
                    buckets[low] = upper;
                    buckets[high] = null;
                }
                else
                {
                    var next = lower.Entries.Length == 1
                        ? BuildBucket([lower.Entries[0], .. upper.Entries], suffix: upper)
                        : BuildBucket([.. upper.Entries.Reverse(), .. lower.Entries], suffix: lower);
                    ReplaceBucket(low, next);
                    ReplaceBucket(high, null);
                }
            }
            usedSlots--;
        }
        if (usedSlots <= arraySize / 4)
        {
            int size = ArraySizeFor(usedSlots * 3 / 2);
            Array.Resize(ref buckets, size);
            arraySize = size;
        }
    }

    private void ResetStorage()
    {
        usedSlots = 0;
        arraySize = 0;
        spareBucketRoots.Clear();
        buckets = [];
    }
}
