namespace Erlang;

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
