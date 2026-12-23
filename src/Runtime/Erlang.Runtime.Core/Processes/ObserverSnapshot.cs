namespace Erlang;

public sealed record ObserverTable(string Name, string Owner, int Objects);

public sealed record ObserverSnapshot(
    int Processes,
    long Messages,
    string LargestMailbox,
    int LargestQueue,
    int Online,
    int Busy,
    int Ready,
    int Tables,
    long Objects,
    long PayloadBytes,
    ObserverTable[] LargestTables,
    bool Partial
);

public sealed partial class ProcessRuntime
{
    // Only queried by the optional observer. Never wait for an actor or call into Erlang.
    public ObserverSnapshot? TryObserve()
    {
        if (!System.Threading.Monitor.TryEnter(gate)) return null;
        try
        {
            if (disposed || IsHaltRequested || !actorDispatcher.TryObserve(out int online, out int busy, out int ready))
                return null;
            int largest = 0;
            Pid? owner = null;
            long total = 0;
            foreach (var (pid, context) in processes)
            {
                int length = context.Mailbox.DebugCount;
                total += length;
                if (length <= largest) continue;
                largest = length;
                owner = pid;
            }
            var snapshot = new ObserverSnapshot(
                processes.Count,
                total,
                owner?.ToString() ?? "",
                largest,
                online,
                busy,
                ready,
                0,
                0,
                0,
                [],
                false
            );

            return etsFoundation?.Observe(snapshot) ?? snapshot;
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }
}

internal sealed partial class RuntimeActorDispatcher
{
    internal bool TryObserve(out int online, out int busy, out int ready)
    {
        online = busy = ready = 0;
        if (!System.Threading.Monitor.TryEnter(gate)) return false;
        try
        {
            foreach (var lane in lanes)
            {
                if (lane.Online)
                {
                    online++;
                    if (lane.HasRunningWork420) busy++;
                }
                ready += lane.Maximum.Count + lane.High.Count + lane.Ordinary.Count + lane.Cleanup.Count + lane.Auxiliary420.Count;
            }

            return true;
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }
}

internal sealed partial class RuntimeEtsFoundation
{
    // Called under the shared process gate. Count metadata without looking at keys, values or table contents.
    internal ObserverSnapshot Observe(ObserverSnapshot snapshot)
    {
        var largest = new List<RuntimeEtsFoundationTable>(9);
        long objects = 0;
        int seen = 0;
        foreach (var table in tables.Values)
        {
            if (++seen > 4096) break;
            objects += table.Objects.Count;
            if (largest.Count == 8 && largest[7].Objects.Count >= table.Objects.Count) continue;
            int i = 0;
            while (i < largest.Count && largest[i].Objects.Count >= table.Objects.Count) i++;
            largest.Insert(i, table);
            if (largest.Count > 8) largest.RemoveAt(8);
        }

        return snapshot with
        {
            Tables = tables.Count,
            Partial = tables.Count > 4096,
            Objects = objects,
            PayloadBytes = accounting.Snapshot().ArrayPayloadBytes,
            LargestTables = largest.Select(t => new ObserverTable(t.Name.Name, t.Owner.ToString(), t.Objects.Count)).ToArray()
        };
    }
}
