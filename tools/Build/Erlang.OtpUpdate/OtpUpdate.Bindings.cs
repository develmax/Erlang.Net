using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private static void BindRuntime(string work)
    {
        string root = Path.Combine(work, "repo");
        var receipt = Read(work, "prepared.json");
        string old = Field(Read(".", Pin), "commit");
        string target = Field(receipt, "commit");
        Check(Field(Read(root, Pin), "commit") == target && Run(
            root,
            "git",
            "rev-parse",
            "HEAD"
        ) == Field(receipt, "head"), Pin);
        const string erts = Original + "/Foundation/Erlang.Otp.Erts.Beam";
        string zip = Path.Combine(work, "base-erts.zip");
        Run(
            root,
            "git",
            "archive",
            "--format=zip",
            "--output=" + zip,
            "HEAD",
            "--",
            erts
        );
        using var archive = ZipFile.OpenRead(zip);
        var replacements = new Dictionary<string, string> { [old] = target };
        foreach (var entry in archive.Entries.Where(item => item.Name.Length > 0))
        {
            using var stream = entry.Open();
            string hash = Convert.ToHexString(SHA256.HashData(stream));
            string updated = Hash(Path.Combine(root, entry.FullName));
            if (hash != updated)
            {
                replacements[hash] = updated;
            }
        }

        var changes = new JsonArray();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src/Runtime"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            string modified = Regex.Replace(
                text,
                "\"([A-F0-9]{64}|[a-f0-9]{40})\"",
                m =>
                replacements.TryGetValue(m.Groups[1].Value, out string? value) ? "\"" + value + "\"" : m.Value
            );
            if (text != modified)
            {
                changes.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
                File.WriteAllText(file, modified);
            }
        }

        if (changes.Count > 0 || !File.Exists(Path.Combine(work, "runtime-bindings.json")))
        {
            Save(Path.Combine(work, "runtime-bindings.json"), changes);
        }
    }
}
