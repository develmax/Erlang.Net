namespace Erlang.Compiler;

internal static class BeamFrameValueLiveness
{
    internal readonly record struct Operation(
        IReadOnlyList<int> Uses,
        int? Definition,
        bool ClobbersXRegisters
    );

    internal readonly record struct Interval(int Value, int Begin, int End);

    // The operation stream uses distinct source value identities. The result of a call
    // is defined after the call invalidates the prior X-register values.
    internal static HashSet<int> FindSavedValues(
        IEnumerable<int> definitionsAtEntry,
        IEnumerable<Operation> operations
    )
    {
        var available = definitionsAtEntry.ToHashSet();
        var clobbered = new HashSet<int>();
        var saved = new HashSet<int>();
        foreach (Operation operation in operations)
        {
            foreach (int use in operation.Uses)
            {
                if (clobbered.Contains(use))
                {
                    saved.Add(use);
                }
            }

            if (operation.ClobbersXRegisters)
            {
                clobbered.UnionWith(available);
                available.Clear();
            }

            if (operation.Definition is int definition)
            {
                available.Add(definition);
            }
        }

        return saved;
    }

    internal static (int Width, Dictionary<int, int> Homes) AllocateYSlots(IEnumerable<Interval> intervals)
    {
        // Like OTP pre-codegen linear_scan, expire values before allocating
        // the next interval and assign the lowest free register in this pool.
        var active = new PriorityQueue<int, int>();
        var free = new SortedSet<int>();
        var unturned = new Dictionary<int, int>();
        int width = 0;
        foreach (Interval interval in intervals.OrderBy(value => value.Begin).ThenBy(value => value.Value))
        {
            while (active.TryPeek(out int retired, out int end) && end <= interval.Begin)
            {
                active.Dequeue();
                free.Add(retired);
            }

            int home;
            if (free.Count == 0)
            {
                home = width++;
            }
            else
            {
                home = free.Min;
                free.Remove(home);
            }

            active.Enqueue(home, interval.End);
            unturned.Add(interval.Value, home);
        }

        // OTP's turn_yregs converts allocation order to the physical frame.
        return (width, unturned.ToDictionary(pair => pair.Key, pair => width - 1 - pair.Value));
    }

    // Allocation order is the first range start, followed by the value identity.
    // Inactive values keep their homes and conflict only on intersecting ranges.
    internal static (int Width, Dictionary<int, int> Homes) AllocateBranchedYSlots(IEnumerable<Interval> intervals)
    {
        var pools = new List<List<Interval>>();
        var homes = new Dictionary<int, int>();
        foreach (var value in intervals.GroupBy(interval => interval.Value)
            .Select(group => group.OrderBy(range => range.Begin).ToArray())
            .OrderBy(ranges => ranges[0].Begin).ThenBy(ranges => ranges[0].Value))
        {
            int home = pools.FindIndex(pool => !pool.Any(occupied => value.Any(range =>
                occupied.Begin < range.End && range.Begin < occupied.End)));
            if (home < 0)
            {
                home = pools.Count;
                pools.Add([]);
            }

            pools[home].AddRange(value);
            homes.Add(value[0].Value, home);
        }

        return (pools.Count, homes.ToDictionary(pair => pair.Key, pair => pools.Count - 1 - pair.Value));
    }
}
