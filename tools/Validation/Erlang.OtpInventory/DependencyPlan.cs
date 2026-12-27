using static InventoryModel;

internal sealed class DependencyPlan
{
    internal sealed record Group(
        int Order,
        string[] Members,
        int[] Prerequisites,
        int ExternalCallers
    );

    internal Dictionary<string, string[]> BlockedBy { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, HashSet<string>> Callers { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> Order { get; } = new(StringComparer.Ordinal);
    internal List<Group> Groups { get; } = [];
    internal string[] ImportsOutsideExportTables { get; }

    internal DependencyPlan(Image[] modules, HashSet<string> registered)
    {
        var exports = modules.SelectMany(m => m.Exports.Select(f => $"{m.Name}:{f}")).ToHashSet(StringComparer.Ordinal);
        var pending = modules.Where(m => m.Api.Any(f => !registered.Contains($"{m.Name}:{f}")))
            .Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        ImportsOutsideExportTables = Sorted(modules.SelectMany(row => row.Imports).Distinct().Except(exports));
        foreach (var name in pending)
            Callers.Add(name, new HashSet<string>(StringComparer.Ordinal));
        foreach (var row in modules)
        {
            var missing = row.Imports.Where(f => !registered.Contains(f) && exports.Contains(f) && !Metadata.Contains(Signature(f)));
            BlockedBy.Add(row.Name, Sorted(missing.Select(Module).Distinct().Where(name => name != row.Name)));
            foreach (var dependency in BlockedBy[row.Name])
                Callers[dependency].Add(row.Name);
        }
        OrderComponents(pending);
    }

    // Collapse mutual dependencies before ranking ready components by external fan-in.
    private void OrderComponents(HashSet<string> pending)
    {
        var component = new Dictionary<string, int>(StringComparer.Ordinal);
        var groups = new List<string[]>();
        var stack = new Stack<string>();
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        var low = new Dictionary<string, int>(StringComparer.Ordinal);

        void Visit(string name)
        {
            int index = indices.Count;
            indices.Add(name, index);
            low.Add(name, index);
            stack.Push(name);

            foreach (var next in BlockedBy[name])
            {
                if (!indices.ContainsKey(next))
                {
                    Visit(next);
                    low[name] = Math.Min(low[name], low[next]);
                }
                else if (!component.ContainsKey(next))
                {
                    low[name] = Math.Min(low[name], indices[next]);
                }
            }
            if (low[name] != index)
                return;

            var members = new List<string>();
            string item;
            do
            {
                item = stack.Pop();
                members.Add(item);
                component.Add(item, groups.Count);
            }
            while (item != name);

            groups.Add(Sorted(members));
        }

        foreach (var name in Sorted(pending))
        {
            if (!indices.ContainsKey(name))
                Visit(name);
        }

        var needs = new HashSet<int>[groups.Count];
        var clients = new List<int>[groups.Count];
        var remaining = new int[groups.Count];
        var priority = new int[groups.Count];
        var ready = new SortedSet<int>(Comparer<int>.Create((left, right) =>
        {
            int comparison = priority[right].CompareTo(priority[left]);

            return comparison != 0 ? comparison : string.CompareOrdinal(groups[left][0], groups[right][0]);
        }));
        for (int i = 0; i < groups.Count; i++)
            clients[i] = [];
        for (int i = 0; i < groups.Count; i++)
        {
            needs[i] = groups[i].SelectMany(name => BlockedBy[name]).Select(name => component[name]).Where(id => id != i).ToHashSet();
            priority[i] = groups[i].SelectMany(name => Callers[name]).Except(groups[i]).Count();
            remaining[i] = needs[i].Count;
            foreach (int dependency in needs[i])
                clients[dependency].Add(i);
            if (remaining[i] == 0)
                ready.Add(i);
        }
        var positions = new int[groups.Count];
        while (ready.Count != 0)
        {
            int id = ready.Min;
            ready.Remove(id);
            int position = Groups.Count + 1;
            positions[id] = position;
            Groups.Add(new(
                position,
                groups[id],
                needs[id].Select(item => positions[item]).Order().ToArray(),
                priority[id]
            ));
            foreach (string member in groups[id])
                Order.Add(member, position);
            foreach (int dependent in clients[id])
            {
                if (--remaining[dependent] == 0)
                    ready.Add(dependent);
            }
        }
        if (Order.Count != pending.Count)
            throw new InvalidDataException(InventoryDiagnostics.Admission);
    }
}
