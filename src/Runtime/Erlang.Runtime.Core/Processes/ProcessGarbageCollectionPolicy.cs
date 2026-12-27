namespace Erlang;

internal sealed class ProcessGarbageCollectionPolicy
{
    private readonly object gate = new();
    private ushort threshold = ProcessFullSweepNames.DefaultThreshold;
    private ushort minorCollections;

    internal (ushort Threshold, ushort MinorCollections) Snapshot
    {
        get
        {
            lock (gate)
                return (threshold, minorCollections);
        }
    }

    internal ushort Threshold
    {
        get
        {
            lock (gate)
                return threshold;
        }
    }

    internal ushort ExchangeThreshold(ushort value)
    {
        lock (gate)
        {
            ushort previous = threshold;
            threshold = value;

            return previous;
        }
    }

    // State advances only after a real collection completes; a failing collector leaves it unchanged.
    internal bool Collect(bool requestedMajor, Action<bool> collector)
        => CollectForArena(requestedMajor, false, collector);

    internal bool CollectForArena(bool requestedMajor, bool hibernate, Action<bool> collector)
    {
        lock (gate)
        {
            bool major = requestedMajor || minorCollections >= threshold;
            collector(major);
            // erl_gc.c garbage_collect_hibernate directly sweeps the live
            // graph. Only an ordinary major_collection resets GEN_GCS.
            if (!hibernate)
                minorCollections = major ? (ushort)0 : checked((ushort)(minorCollections + 1));

            return major;
        }
    }
}
