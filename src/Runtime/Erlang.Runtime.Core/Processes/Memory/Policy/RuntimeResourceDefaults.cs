namespace Erlang;

// One instance per logical VM. No static default shared by .NET hosts/VMs.
internal sealed class RuntimeResourceDefaults(PinnedHeapSizeClasses classes, ProcessResourcePolicy initial)
{
    private readonly object gate = new();
    private ProcessResourcePolicy current = initial;

    internal ProcessResourcePolicy Snapshot
    {
        get
        {
            lock (gate) return current;
        }
    }

    internal ProcessResourcePolicy ExchangeMinimumHeap(Term value)
        => ExchangeRoundedMinimum(classes.Next(classes.NonnegativeSmall(value)), binary: false);

    internal ProcessResourcePolicy ExchangeMinimumBinaryHeap(Term value)
        => ExchangeRoundedMinimum(classes.Next(classes.NonnegativeSmall(value)), binary: true);

    internal ProcessResourcePolicy ExchangeRoundedMinimum(ulong next, bool binary)
    {
        lock (gate)
        {
            var previous = current;
            current = binary ? current with { MinimumBinaryHeapWords = next } : current with { MinimumHeapWords = next };

            return previous;
        }
    }

    internal ProcessResourcePolicy ExchangeFullSweep(Term value)
    {
        ushort next = ProcessResourcePolicyParser.SystemSweep(classes, value);
        lock (gate)
        {
            var previous = current;
            current = current with { FullSweepAfter = next };

            return previous;
        }
    }
}
