using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class OtpUpdate
{
    private static Dictionary<string, ReadOnlyMemory<byte>> Chunks(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        var chunks = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        Check(data.AsSpan(0, 4).SequenceEqual("FOR1"u8) && data.AsSpan(8, 4).SequenceEqual("BEAM"u8), path);
        Check(BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4, 4)) == data.Length - 8, path);
        int offset = 12;
        while (offset <= data.Length - 8)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset + 4, 4));
            Check(length >= 0 && length <= data.Length - offset - 8, path);
            chunks.Add(System.Text.Encoding.ASCII.GetString(data, offset, 4), data.AsMemory(offset + 8, length));
            offset = checked(offset + 8 + ((length + 3) & ~3));
        }

        Check(offset == data.Length && chunks.ContainsKey("Code"), path);

        return chunks;
    }

    private static Dictionary<string, string> Results(string folder, string version, HashSet<string> scope)
    {
        var report = Read(folder, "report.json");
        var items = report["Modules"]!.AsArray().ToDictionary(row => Field(row!, "Beam").Replace('\\', '/'), row => Field(row!, "Status"));
        Check(Field(report, "OtpVersion") == version && scope.SetEquals(items.Keys) &&
            report["Total"]!.GetValue<int>() == scope.Count, folder);

        return items;
    }

    private static void Compare(
        string work,
        string beam,
        string managed,
        string result
    )
    {
        var receipt = Read(work, "prepared.json");
        string version = Field(receipt, "tag")[4..];
        string repo = Path.Combine(work, "repo");
        string original = Path.Combine(repo, "artifacts/library376-official-compiler/installed");
        var reference = Read(repo, Reference + "/independent-images.json").AsObject();
        var scope = reference.Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        var beams = Results(beam, version, scope);
        var clr = Results(managed, version, scope);
        var images = new JsonObject();
        var loaded = File.ReadLines(Path.Combine(managed, "initialization.jsonl")).Select(line => JsonNode.Parse(line)!)
            .ToDictionary(row => Field(row, "target").Replace('\\', '/'));
        Check(scope.SetEquals(loaded.Keys), managed);
        string outputs = Path.Combine(beam, "report.json.generated");
        Check(
            Directory.EnumerateFiles(outputs, "*.beam", SearchOption.AllDirectories)
            .All(file => scope.Contains(Path.GetRelativePath(outputs, file).Replace('\\', '/'))),
            outputs
        );
        Check(!Inside(beam, original) && !Inside(original, beam), beam);
        Run(
            result,
            "py",
            "-3",
            "-B",
            "-c",
            "import pathlib,sys; a,b=map(pathlib.Path,sys.argv[1:]); sys.exit(any((b/p.relative_to(a)).samefile(p) for p in a.rglob('*.beam')))",
            outputs,
            original
        );
        var differences = new List<string>();
        int exact = 0;
        int sameCode = 0;
        int built = 0;
        int initialized = 0;
        int invoked = 0;
        foreach (string name in scope.Order(StringComparer.Ordinal))
        {
            Check(Inside(Path.GetFullPath(name, original), original), name);
            string source = Path.Combine(original, name);
            string image = Path.Combine(outputs, name);
            string expected = Hash(source);
            Check(Field(reference[name]!, "otp") == expected.ToLowerInvariant(), name);
            string? actual = File.Exists(image) ? Hash(image) : null;
            bool equal = expected == actual && File.ReadAllBytes(source).AsSpan().SequenceEqual(File.ReadAllBytes(image));
            var left = Chunks(source);
            var right = actual == null ? [] : Chunks(image);
            var changed = left.Keys.Union(right.Keys).Where(key =>
                !left.TryGetValue(key, out var first) || !right.TryGetValue(key, out var second) ||
                !first.Span.SequenceEqual(second.Span)).Order(StringComparer.Ordinal).ToArray();
            differences.AddRange(changed);
            bool code = !changed.Contains("Code");
            Check(equal == (beams[name] == "Equal"), name);
            if (equal)
            {
                exact++;
            }

            if (code)
            {
                sameCode++;
            }

            if (clr[name] == "Built")
            {
                Check(new FileInfo(Path.Combine(managed, "report.json.assemblies", Path.ChangeExtension(name, ".dll"))).Length > 0, name);
                Check(new FileInfo(Path.Combine(managed, "report.json.sources", Path.ChangeExtension(name, ".g.cs"))).Length > 0, name);
                built++;
            }

            bool ready = loaded[name]["initialized"]!.GetValue<bool>();
            if (ready)
            {
                initialized++;
            }

            if (loaded[name]["function"] != null && loaded[name]["error"] == null && loaded[name]["value"] != null)
            {
                invoked++;
            }

            images.Add(
                name,
                new JsonObject
                {
                    ["reference"] = expected,
                    ["candidate"] = actual,
                    ["equal"] = equal,
                    ["code"] = code,
                    ["changedChunks"] = JsonSerializer.SerializeToNode(changed),
                    ["beam"] = beams[name],
                    ["clr"] = clr[name],
                    ["initialized"] = ready
                }
            );
        }

        Save(Path.Combine(result, "modules.json"), images);
        var summary = new JsonObject
        {
            ["tag"] = Field(receipt, "tag"),
            ["total"] = scope.Count,
            ["exact"] = exact,
            ["sameCode"] = sameCode,
            ["changedChunks"] = JsonSerializer.SerializeToNode(differences.CountBy(key => key).ToDictionary()),
            ["beamStatuses"] = JsonSerializer.SerializeToNode(beams.Values.CountBy(v => v).ToDictionary()),
            ["managedStatuses"] = JsonSerializer.SerializeToNode(clr.Values.CountBy(v => v).ToDictionary()),
            ["built"] = built,
            ["initialized"] = initialized,
            ["invoked"] = invoked,
            ["promotionReady"] = false
        };
        Save(Path.Combine(result, "summary.json"), summary);
        Console.WriteLine(summary.ToJsonString());
        Run(
            result,
            "py",
            "-3",
            "-B",
            Path.Combine(repo, Corpus, "verify-managed.py"),
            managed
        );
        Run(
            result,
            "py",
            "-3",
            "-B",
            Path.Combine(repo, Corpus, "verify-loading.py"),
            managed,
            original
        );
        Check(exact == scope.Count && built == scope.Count && initialized == scope.Count && invoked == 4, result);
    }
}
