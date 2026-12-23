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
        ["analysis"] = "ERL1099"
    };

    // Cache only clean analyses. Never suppress a warning or reuse a failed
    // result. Hash the deployed binaries and header tree as well as inputs.
    private static string Fingerprint(string[] inputs)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string root = AppContext.BaseDirectory;
        string headers = Path.Combine(root, "headers");
        var tools = Directory.EnumerateFiles(root, "*.dll")
            .Append(Path.Combine(root, "otp.behaviours.json"));
        if (Directory.Exists(headers)) tools = tools.Concat(Directory.EnumerateFiles(headers, "*.hrl", SearchOption.AllDirectories));
        foreach (string path in tools.Order(StringComparer.Ordinal).Concat(inputs))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(path));
            hash.AppendData([0]);
            if (!File.Exists(path)) return "";
            using var stream = File.OpenRead(path);
            hash.AppendData(SHA256.HashData(stream));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public static int Run(string mode, string report, string manifest)
    {
        bool strict = mode.Equals("Error", StringComparison.OrdinalIgnoreCase);
        if (!strict && !mode.Equals("Warning", StringComparison.OrdinalIgnoreCase)) return 2;
        var results = new List<object>();
        string level = strict ? "error" : "warning";

        void Emit(
            string path,
            string code,
            string text,
            int line,
            int column
        )
        {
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
        var inputs = File.ReadAllLines(manifest).Where(x => x.EndsWith(".erl") || x.EndsWith(".hrl"))
            .Select(Path.GetFullPath).Distinct().Order(StringComparer.Ordinal).ToArray();
        string cache = manifest + ".clean";
        string fingerprint = Fingerprint(inputs);
        bool cached = fingerprint.Length > 0 && File.Exists(cache) && File.ReadAllText(cache) == fingerprint;
        if (cached) Console.WriteLine("Erlang.Net analysis reused clean project.");
        else File.Delete(cache);
        workspace.Load(inputs);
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
        var driver = new { name = "Erlang.Net", rules = Rules.Select(x => new { id = x.Value, name = x.Key }) };
        var run = new { tool = new { driver }, columnKind = "utf16CodeUnits", properties = new { cacheHit = cached }, results };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        File.WriteAllText(report, JsonSerializer.Serialize(new { version = "2.1.0", runs = new[] { run } }));

        if (!cached && results.Count == 0 && fingerprint.Length > 0 && fingerprint == Fingerprint(inputs))
            File.WriteAllText(cache, fingerprint);

        return strict && results.Count != 0 ? 1 : 0;
    }
}
