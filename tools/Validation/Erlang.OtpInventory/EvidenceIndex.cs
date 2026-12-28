using static InventoryModel;

internal sealed class EvidenceIndex
{
    private const string CompatibilityPrefix = "tools/Validation/Erlang.";
    private const string CompatibilitySuffix = "Compatibility";
    private const string ManagedDirectory = "src/Otp/Managed";
    private const string RuntimeDirectory = "src/Runtime";

    internal Dictionary<string, string> DifferentialTools { get; } = new(StringComparer.Ordinal);
    internal SortedDictionary<string, string[]> Markers { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, Entry[]> LedgerEntries { get; }

    internal EvidenceIndex(string repository, Ledger ledger)
    {
        LedgerEntries = ledger.Entries.GroupBy(m => m.Module).ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateDirectories(Path.Combine(repository, "tools/Validation"), "Erlang.*Compatibility"))
        {
            string relative = DistributionFiles.Relative(repository, path);
            string key = relative[CompatibilityPrefix.Length..^CompatibilitySuffix.Length].ToLowerInvariant();
            DifferentialTools.Add(key, relative);
        }
        var markers = new Dictionary<string, List<string>>(StringComparer.Ordinal)
        {
            ["NotImplementedException"] = [],
            ["NotSupportedException"] = [],
            ["erl.exe"] = [],
            ["escript.exe"] = []
        };
        foreach (string root in new[] { ManagedDirectory, RuntimeDirectory })
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(repository, root), "*.cs", SearchOption.AllDirectories))
            {
                string relative = DistributionFiles.Relative(repository, path);
                if (relative.Split('/').Any(part => part is "bin" or "obj"))
                    continue;
                int line = 0;
                foreach (string text in File.ReadLines(path))
                {
                    line++;
                    foreach (var (marker, hits) in markers)
                    {
                        if (text.Contains(marker, StringComparison.Ordinal)
                            && (root == ManagedDirectory || marker != "NotSupportedException"))
                            hits.Add($"{relative}:{line}");
                    }
                }
            }
        }
        foreach (var (key, locations) in markers)
            Markers.Add(key, Sorted(locations));
    }

    internal string? Tool(string module)
        => DifferentialTools.GetValueOrDefault(module.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant());
}
