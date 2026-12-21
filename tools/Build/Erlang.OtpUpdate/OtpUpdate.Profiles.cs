using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private static void Queues(string work, string output)
    {
        string root = Path.Combine(work, "repo");
        string library = Path.Combine(root, "artifacts/library376-official-compiler/installed/lib");
        var all = File.ReadAllLines(Path.Combine(root, Reference, "all.txt"));
        var boot = File.ReadLines(Path.Combine(root, Boot)).Select(line => Regex.Match(line, @"^\s+// (\w+)$"))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).ToArray();
        Check(boot.Length > 0, Boot);
        var inputs = boot.Select(name => all.Single(p => p.EndsWith("/ebin/" + name + ".beam", StringComparison.Ordinal))).ToArray();
        var platform = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(Path.Combine(root, Corpus, "Inputs/prebuild"), "*.skip"))
        {
            string prefix = "lib/" + Path.GetFileNameWithoutExtension(file) + "-";
            foreach (string relative in File.ReadLines(file).Where(p => p.EndsWith(".beam", StringComparison.Ordinal)))
            {
                platform.Add(all.Single(p => p.StartsWith(prefix, StringComparison.Ordinal) && p.EndsWith("/" + relative, StringComparison.Ordinal)));
            }
        }

        foreach (string file in Directory.EnumerateFiles(library, "*.S", SearchOption.AllDirectories))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            platform.Add(all.Single(p => p.EndsWith("/ebin/" + name + ".beam", StringComparison.Ordinal)));
        }

        var regenerated = new HashSet<string>(StringComparer.Ordinal);
        foreach (string app in Directory.GetDirectories(library))
        {
            string folder = Path.Combine(app, "asn1");
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (string schema in Directory.GetFiles(folder, "*.asn1"))
            {
                string module = Path.GetFileNameWithoutExtension(schema);
                string beam = "lib/" + Path.GetFileName(app) + "/ebin/" + module + ".beam";
                if (all.Contains(beam) && !Directory.EnumerateFiles(app, module + ".erl", SearchOption.AllDirectories).Any())
                {
                    regenerated.Add(beam);
                }
            }
        }

        File.WriteAllLines(Path.Combine(output, "schemas.txt"), regenerated.Except(platform).Order(StringComparer.Ordinal));
        File.WriteAllLines(Path.Combine(output, "boot.txt"), inputs);
        File.WriteAllLines(Path.Combine(output, "platform.txt"), platform.Order(StringComparer.Ordinal));
        File.WriteAllLines(Path.Combine(output, "prebuilt.txt"), all.Except(platform));
    }

    private static void Profiles(
        string work,
        string target,
        string control,
        string output,
        string? schemaRun
    )
    {
        Queues(work, output);
        var platform = File.ReadAllLines(Path.Combine(output, "platform.txt")).ToHashSet(StringComparer.Ordinal);
        var prebuilt = File.ReadAllLines(Path.Combine(output, "prebuilt.txt")).ToHashSet(StringComparer.Ordinal);
        var all = platform.Union(prebuilt).ToHashSet(StringComparer.Ordinal);
        string version = Field(Read(work, "prepared.json"), "tag")[4..];
        Results(target, version, all);
        Results(control, version, prebuilt);
        var runs = new Dictionary<string, HashSet<string>> { [target] = platform, [control] = prebuilt };
        if (schemaRun != null)
        {
            var schemas = File.ReadAllLines(Path.Combine(output, "schemas.txt")).ToHashSet(StringComparer.Ordinal);
            Results(schemaRun, version, schemas);
            prebuilt.ExceptWith(schemas);
            runs.Add(schemaRun, schemas);
        }

        var rows = new JsonArray();
        foreach (var (run, members) in runs)
        {
            foreach (var row in Read(run, "report.json")["Modules"]!.AsArray())
            {
                string path = Field(row!, "Beam").Replace('\\', '/');
                if (!members.Contains(path))
                {
                    continue;
                }

                string relative = Path.Combine("report.json.generated", path);
                string destination = Path.Combine(output, relative);
                Check(Inside(Path.GetFullPath(destination), output), path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(Path.Combine(run, relative), destination);
                rows.Add(row!.DeepClone());
            }
        }

        var counts = rows.CountBy(row => Field(row!, "Status")).ToDictionary();
        Save(
            Path.Combine(output, "report.json"),
            new JsonObject
            {
                ["OtpVersion"] = version,
                ["Total"] = rows.Count,
                ["Counts"] = JsonSerializer.SerializeToNode(counts),
                ["Modules"] = rows
            }
        );
        foreach (string file in new[] { "queue.txt", "reference-sha256.json" })
        {
            File.Copy(Path.Combine(work, "admission", file), Path.Combine(output, file));
        }
    }
}
