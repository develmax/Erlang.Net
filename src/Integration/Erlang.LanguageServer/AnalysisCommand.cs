using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Erlang.LanguageServer;

internal static class AnalysisCommand
{
    private static readonly Dictionary<string, string> Rules = new()
    {
        ["return-type"] = "ERL1001",
        ["argument-type"] = "ERL1002",
        ["contract-domain"] = "ERL1003",
        ["callback-type"] = "ERL1004",
        ["missing-callback"] = "ERL1005",
        ["impossible-call"] = "ERL1006",
        ["impossible-match"] = "ERL1007",
        ["bad-arithmetic"] = "ERL1008",
        ["unreachable-clause"] = "ERL1009",
        ["impossible-guard"] = "ERL1010",
        ["unreachable-expression"] = "ERL1011",
        ["package-table"] = "ERL1012",
        ["callback-argument"] = "ERL1013",
        ["callback-result"] = "ERL1014",
        ["missing-key"] = "ERL1015",
        ["bad-record"] = "ERL1016",
        ["bad-segment"] = "ERL1017",
        ["analysis"] = "ERL1099"
    };

    // Only a clean, identical snapshot bypasses diagnostics. Module summaries
    // can also be reused when warnings must be emitted again.
    private static string ToolIdentity()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string root = AppContext.BaseDirectory;
        string headers = Path.Combine(root, "headers");
        var tools = Directory.EnumerateFiles(root, "*.dll")
            .Append(Path.Combine(root, "otp.behaviours.json"));
        if (Directory.Exists(headers)) tools = tools.Concat(Directory.EnumerateFiles(headers, "*.hrl", SearchOption.AllDirectories));
        foreach (string path in tools.Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(path));
            hash.AppendData([0]);
            if (!File.Exists(path)) return "";
            using var stream = File.OpenRead(path);
            hash.AppendData(SHA256.HashData(stream));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string Digest(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string FileDigest(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static PersistentLookupTable Previous(string path)
    {
        try
        {
            return PersistentLookupTable.Read(path);
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public static int Run(string mode, string report, string manifest)
    {
        bool strict = mode.Equals("Error", StringComparison.OrdinalIgnoreCase);
        if (!strict && !mode.Equals("Warning", StringComparison.OrdinalIgnoreCase)) return 2;
        var results = new List<object>();
        string level = strict ? "error" : "warning";

        bool incomplete = false;

        void Emit(
            string path,
            string code,
            string text,
            int line,
            int column
        )
        {
            if (code is "analysis" or "package-table") incomplete = true;
            var ruleId = Rules[code];
            var physicalLocation = new
            {
                artifactLocation = new { uri = new Uri(path).AbsoluteUri },
                region = new { startLine = line, startColumn = column }
            };
            results.Add(new { ruleId, level, message = new { text }, locations = new[] { new { physicalLocation } } });
            Console.WriteLine($"{path}({line},{column}): {level} {ruleId}: {text.ReplaceLineEndings(" ")}");
        }

        using var workspace = new Workspace();
        var lines = File.ReadAllLines(manifest);
        var inputs = lines.Where(x => !x.Contains('|') && (x.EndsWith(".erl") || x.EndsWith(".hrl")))
            .Select(Path.GetFullPath).Distinct().Order(StringComparer.Ordinal).ToArray();
        var sources = lines.Where(x => x.StartsWith("Own|", StringComparison.Ordinal))
            .Select(x => Path.GetFullPath(x[4..])).ToHashSet();
        string folder = Path.GetDirectoryName(Path.GetFullPath(manifest))!;
        string cache = Path.Combine(folder, "project.plt.json");
        string export = Path.Combine(folder, PersistentLookupTable.FileName);
        var previous = Previous(cache);
        var assets = lines.SingleOrDefault(x => x.StartsWith("Assets|", StringComparison.Ordinal))?.Split('|');
        var packages = assets is [_, string file, string tfm] && File.Exists(file)
            ? NuGetAnalysis.Load(file, tfm) : new NuGetAnalysis.Resolution(new(), [], []);
        foreach (var warning in packages.Warnings) Emit(
            Path.GetFullPath(manifest),
            "package-table",
            warning,
            1,
            1
        );
        workspace.Packages = packages.Table;
        string tools = ToolIdentity();

        string Fingerprint() => Digest(JsonSerializer.Serialize(new
        {
            tools,
            sources,
            files = inputs.Select(x => new { x, digest = File.Exists(x) ? FileDigest(x) : "" }),
            packages = packages.Table.Digests()
        }));

        string fingerprint = Fingerprint();
        bool cached = results.Count == 0 && previous.Snapshot == fingerprint &&
            File.Exists(export) && previous.InterfaceHash == FileDigest(export);
        var reused = new List<string>();
        var analyzed = new List<string>();
        if (cached) reused.AddRange(previous.Modules.Select(x => x.Name));
        workspace.Load(inputs);
        var docs = new List<Document>();
        var stamps = new Dictionary<string, string>();
        foreach (var path in inputs.Where(p => !cached && p.EndsWith(".erl")))
        {
            var doc = workspace.Get(path);
            if (doc == null)
            {
                Emit(
                    path,
                    "analysis",
                    "Cannot read source for analysis.",
                    1,
                    1
                );
                continue;
            }
            var stamp = Digest(JsonSerializer.Serialize(new
            {
                tools,
                path,
                doc.Text,
                headers = doc.Headers.Order(StringComparer.Ordinal)
                    .Select(h => new { h, digest = File.Exists(h) ? FileDigest(h) : "" })
            }));
            if (!stamps.TryAdd(doc.Module, stamp))
            {
                Emit(
                    path,
                    "analysis",
                    $"Duplicate module {doc.Module}.",
                    1,
                    1
                );
                continue;
            }
            docs.Add(doc);
        }
        var reusable = previous.Reusable(stamps, workspace.Packages);
        var prior = previous.Modules.ToDictionary(m => m.Name);
        foreach (var doc in docs)
        {
            if (reusable.Contains(doc.Module) && doc.Restore(prior[doc.Module])) reused.Add(doc.Module);
            else analyzed.Add(doc.Module);
        }
        foreach (var doc in docs)
        {
            string path = doc.FilePath;
            doc.Analyze(workspace);
            foreach (var finding in doc.Diagnostics)
            {
                var diagnostic = JsonSerializer.SerializeToElement(finding);
                if (!diagnostic.TryGetProperty("code", out var property)) continue;
                string? code = property.GetString();
                if (code == null || !Rules.ContainsKey(code) && diagnostic.GetProperty("severity").GetInt32() != 1) continue;
                var start = diagnostic.GetProperty("range").GetProperty("start");
                Emit(
                    path,
                    Rules.ContainsKey(code) ? code : "analysis",
                    diagnostic.GetProperty("message").GetString()!,
                    start.GetProperty("line").GetInt32() + 1,
                    start.GetProperty("character").GetInt32() + 1
                );
            }
        }
        if (!cached)
        {
            if (fingerprint != Fingerprint())
                Emit(
                    Path.GetFullPath(manifest),
                    "analysis",
                    "Inputs changed during analysis.",
                    1,
                    1
                );
            if (incomplete)
            {
                File.Delete(export);
                File.Delete(cache);
            }
            else
            {
                var api = new PersistentLookupTable
                {
                    Modules = docs.Where(x => sources.Contains(x.FilePath)).Select(x => x.Snapshot(true)).ToArray()
                };
                api.Write(export);
                new PersistentLookupTable
                {
                    Modules = docs.Select(x => x.Snapshot(false, stamps[x.Module])).ToArray(),
                    External = workspace.Packages.Digests(),
                    Snapshot = results.Count == 0 ? fingerprint : null,
                    InterfaceHash = FileDigest(export)
                }.Write(cache);
            }
        }

        var driver = new { name = "Erlang.Net", rules = Rules.Select(x => new { id = x.Value, name = x.Key }) };
        var run = new { tool = new { driver }, columnKind = "utf16CodeUnits", properties = new { cacheHit = cached, reused, analyzed, packages = packages.Packages }, results };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        File.WriteAllText(report, JsonSerializer.Serialize(new { version = "2.1.0", runs = new[] { run } }));

        return strict && results.Count != 0 ? 1 : 0;
    }
}
