using System.Text.Json;

namespace Erlang.Analysis;

/// <summary>Resolve only packages selected by NuGet for the requested target.</summary>
public static class NuGetAnalysis
{
    public sealed record Resolution(PersistentLookupTable Table, string[] Packages, string[] Warnings);

    public static Resolution Load(string assets, string? framework = null)
    {
        var warnings = new List<string>();
        var packages = new List<string>();
        var modules = new Dictionary<string, PersistentLookupTable.Summary>();
        var ambiguous = new HashSet<string>();
        try
        {
            using var file = File.OpenRead(assets);
            using var document = JsonDocument.Parse(file);
            var root = document.RootElement;
            var targets = root.GetProperty("targets");
            framework ??= targets.EnumerateObject().First(t => !t.Name.Contains('/')).Name;
            var target = targets.GetProperty(framework);
            var libraries = root.GetProperty("libraries");
            var folders = root.GetProperty("packageFolders").EnumerateObject().Select(x => x.Name).ToArray();
            string prefix = $"erlang/{framework.Split('/')[0]}/analysis.v";
            foreach (var package in target.EnumerateObject())
            {
                if (package.Value.GetProperty("type").GetString() != "package") continue;
                var library = libraries.GetProperty(package.Name);
                var relative = library.GetProperty("path").GetString()!;
                if (!library.TryGetProperty("files", out var files)) continue;
                var artifacts = files.EnumerateArray().Select(x => x.GetString()!)
                    .Where(x => x.StartsWith(prefix, StringComparison.Ordinal) && x.EndsWith(".json", StringComparison.Ordinal)).ToArray();
                if (artifacts.Length == 0) continue;
                var expected = $"erlang/{framework.Split('/')[0]}/{PersistentLookupTable.FileName}";
                if (!artifacts.Contains(expected) && artifacts.Contains(prefix + "2.json")) expected = prefix + "2.json";
                if (!artifacts.Contains(expected) && artifacts.Contains(prefix + "1.json")) expected = prefix + "1.json";
                if (!artifacts.Contains(expected))
                {
                    warnings.Add($"{package.Name} has no supported analysis format.");
                    continue;
                }
                try
                {
                    if (Path.IsPathRooted(relative) || relative.Split('/', '\\') is not [string id, string version] ||
                        id is "." or ".." || version is "." or ".." ||
                        !string.Equals(id + "/" + version, package.Name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid restored package path.");
                    var path = folders.Select(folder => Path.Combine(folder, relative, expected)).FirstOrDefault(File.Exists);
                    if (path == null) throw new InvalidDataException("Missing restored analysis table.");
                    var table = PersistentLookupTable.Read(path);
                    packages.Add(package.Name);
                    foreach (var entry in table.Modules)
                    {
                        if (ambiguous.Contains(entry.Name)) continue;
                        if (modules.TryGetValue(entry.Name, out var existing) && existing.Digest() != entry.Digest())
                        {
                            warnings.Add($"Conflicting package summaries for module {entry.Name}.");
                            ambiguous.Add(entry.Name);
                            modules.Remove(entry.Name);
                            continue;
                        }
                        modules[entry.Name] = entry;
                    }
                }
                catch (Exception e) when (e is InvalidDataException or IOException or JsonException or UnauthorizedAccessException)
                {
                    warnings.Add($"{package.Name} has unusable analysis data. {e.Message}");
                }
            }
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or KeyNotFoundException or UnauthorizedAccessException or ArgumentException)
        {
            warnings.Add($"Could not read restored NuGet graph. {e.Message}");
        }

        return new(
            new() { Modules = modules.Values.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray() },
            packages.ToArray(),
            warnings.ToArray()
        );
    }
}
