using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private static IEnumerable<JsonObject> Objects(JsonNode? node)
    {
        if (node is JsonObject item)
        {
            yield return item;
        }

        IEnumerable<JsonNode?> children = node switch
        {
            JsonObject obj => obj.Select(pair => pair.Value),
            JsonArray items => items,
            _ => []
        };
        foreach (var child in children.SelectMany(Objects))
        {
            yield return child;
        }
    }

    private static void Contracts(string work, string source)
    {
        string root = Path.Combine(work, "repo");
        var receipt = Read(work, "prepared.json");
        string target = Field(receipt, "commit");
        string tag = Field(receipt, "tag");
        var baseline = JsonNode.Parse(Run(
            root,
            "git",
            "show",
            "HEAD:" + Pin
        ))!;
        string old = Field(baseline, "commit");
        string previous = Field(baseline, "tag")[4..];
        Check(
            Run(
                root,
                "git",
                "rev-parse",
                "HEAD"
            ) == Field(receipt, "head") &&
            Run(
                source,
                "git",
                "rev-parse",
                "refs/tags/" + tag + "^{commit}"
            ) == target,
            tag
        );
        string pattern = old + "|" + Regex.Escape(previous);
        var matches = Run(
            root,
            "git",
            "grep",
            "-l",
            "-E",
            pattern,
            "--",
            "tools/*.json",
            "tests/*.json",
            "src/*.json",
            ".github"
        )
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Check(!matches.Any(p => p.StartsWith(".github/workflows/", StringComparison.Ordinal)), pattern);
        string proposal = Path.Combine(work, "review");
        Directory.CreateDirectory(proposal);
        string zip = Path.Combine(work, "bindings.zip");
        var changes = Run(
            root,
            "git",
            "diff",
            "--name-only",
            "--diff-filter=M",
            "HEAD",
            "--",
            "tools",
            "tests",
            "src",
            ".github"
        )
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var upstream = Run(
            source,
            "git",
            "diff",
            "--name-only",
            old,
            target
        ).Split('\n').ToHashSet(StringComparer.Ordinal);
        var tracked = new Dictionary<string, (byte[] Before, byte[] After)>();
        foreach (string[] batch in changes.Order(StringComparer.Ordinal).Chunk(64))
        {
            Run(root, "git", ["archive", "--format=zip", "--output=" + zip, "HEAD", "--", .. batch]);
            using var snapshot = ZipFile.OpenRead(zip);
            foreach (string path in batch)
            {
                using var stream = snapshot.GetEntry(path)!.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                tracked.Add(path, (memory.ToArray(), File.ReadAllBytes(Path.Combine(root, path))));
            }
        }

        byte[] Blob(string tree, string revision, string path)
        {
            Run(
                tree,
                "git",
                "archive",
                "--format=zip",
                "--output=" + zip,
                revision,
                "--",
                path
            );
            using var archive = ZipFile.OpenRead(zip);
            using var stream = archive.GetEntry(path)!.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);

            return memory.ToArray();
        }

        var review = new JsonArray();
        foreach (string file in matches)
        {
            if (!file.EndsWith(".json", StringComparison.Ordinal) || !file.StartsWith("tools/", StringComparison.Ordinal))
            {
                review.Add(new JsonObject { ["retained"] = file });
                continue;
            }

            string text = File.ReadAllText(Path.Combine(root, file));
            string next = text.Replace(old, target, StringComparison.Ordinal).Replace(previous, tag[4..], StringComparison.Ordinal);
            var doc = JsonNode.Parse(next)!;
            int hashes = 0;
            var unresolved = new JsonArray();
            foreach (var row in Objects(doc))
            {
                if (row["Path"] is not JsonValue pathValue || row["Sha256"] is not JsonValue hashValue)
                {
                    continue;
                }

                string path = pathValue.ToString();
                if (!changes.Contains(path) && !upstream.Contains(path))
                {
                    continue;
                }

                if (!tracked.TryGetValue(path, out var pair))
                {
                    pair = (Blob(source, old, path), Blob(source, target, path));
                    tracked.Add(path, pair);
                }

                byte[] Normalize(byte[] bytes) => row["HashMode"]?.ToString() == "TextLF"
                    ? Encoding.UTF8.GetBytes(new UTF8Encoding(false, true).GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal)) : bytes;
                byte[] before = Normalize(pair.Before);
                byte[] after = Normalize(pair.After);
                if (!Convert.ToHexString(SHA256.HashData(before)).Equals(hashValue.ToString(), StringComparison.OrdinalIgnoreCase)
                    || row["Bytes"] != null && row["Bytes"]!.ToString() != before.Length.ToString())
                {
                    unresolved.Add(path);
                    continue;
                }

                row["Sha256"] = Convert.ToHexString(SHA256.HashData(after));
                if (row["Bytes"] != null)
                {
                    row["Bytes"] = after.Length;
                }

                hashes++;
            }

            string destination = Path.Combine(proposal, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            Save(destination, doc);
            review.Add(new JsonObject { ["draft"] = file, ["refreshed"] = hashes, ["unresolved"] = unresolved });
        }

        Save(Path.Combine(work, "contracts.json"), review);
        Save(
            Path.Combine(work, "contracts-inputs.json"),
            new JsonObject
            {
                ["boot"] = Hash(Path.Combine(root, Boot)),
                ["report"] = Hash(Path.Combine(work, "contracts.json"))
            }
        );
        File.Delete(zip);
    }
}
