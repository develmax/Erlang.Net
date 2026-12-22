using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private string ReleaseName => "otp_win64_" + tag[4..] + ".zip";
    private string ReleaseUrl => Official + "/releases/download/" + tag + "/" + ReleaseName;
    private string Source => Path.Combine(output, "upstream");

    private string AppRoot(string name) => "lib/" + name + "-" + versions[name] + "/";

    private static string Hash(string path)
    {
        using var input = File.OpenRead(path);

        return Convert.ToHexString(SHA256.HashData(input));
    }

    internal async Task Stage(string? archive, string? expected)
    {
        if (archive is null)
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(45) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Erlang.Net-OtpUpdate/1");
            var release = await client.GetFromJsonAsync<JsonObject>("https://api.github.com/repos/erlang/otp/releases/tags/" + tag);
            if (release!["tag_name"]!.ToString() != tag || release["draft"]!.GetValue<bool>() || release["prerelease"]!.GetValue<bool>())
            {
                throw new InvalidDataException(UpdateMessages.WrongPin);
            }

            var asset = release["assets"]!.AsArray().Single(a => a!["name"]!.ToString() == ReleaseName);
            expected = asset!["digest"]!.ToString().Replace("sha256:", "", StringComparison.Ordinal);
            archive = Path.Combine(output, ReleaseName);
            await using var stream = await client.GetStreamAsync(ReleaseUrl);
            await using var file = File.Open(archive, FileMode.CreateNew);
            await stream.CopyToAsync(file);
        }

        using var input = File.OpenRead(archive);
        string digest = Convert.ToHexString(SHA256.HashData(input));
        if (!digest.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(UpdateMessages.WrongArchive);
        }

        input.Position = 0;
        using var zip = new ZipArchive(input);
        var entries = zip.Entries.Where(e => e.Name.Length > 0).ToDictionary(e => e.FullName);
        using var reader = new StreamReader(entries["releases/" + tag[4..].Split('.')[0] + "/OTP_VERSION"].Open());
        if (reader.ReadToEnd().Trim() != tag[4..])
        {
            throw new InvalidDataException(UpdateMessages.WrongPin);
        }

        report["archive"] = digest;
        report["url"] = ReleaseUrl;
        string snapshot = Path.Combine(output, "snapshot.zip");
        Run(
            ".",
            "git",
            "archive",
            "--format=zip",
            "--output=" + snapshot,
            report["project"]!.ToString(),
            "src",
            "tools",
            "build",
            "licenses",
            Pin,
            "Directory.Build.props",
            "LICENSE"
        );
        ZipFile.ExtractToDirectory(snapshot, Candidate);
        var target = baseline.DeepClone();
        target["tag"] = tag;
        target["commit"] = Commit;
        Save(Path.Combine(Candidate, Pin), target);
        Import(entries, digest);
        Generate(entries);
    }

    private void Import(Dictionary<string, ZipArchiveEntry> entries, string digest)
    {
        var files = new JsonArray();
        var replacements = new Dictionary<string, string>();
        int beams = 0;
        foreach (string descriptor in Directory.GetFiles(Path.Combine(Candidate, Original), "*.app", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(descriptor);
            string prefix = AppRoot(name);
            string root = Path.GetDirectoryName(descriptor)!;
            if (Path.GetFileName(root) == "ebin")
            {
                root = Path.GetDirectoryName(root)!;
            }

            var provider = entries.Values.Where(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal)).ToLookup(e => e.Name);
            var modules = new HashSet<string>();
            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                if (path.EndsWith(".json", StringComparison.Ordinal))
                {
                    continue;
                }

                string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!entries.TryGetValue(prefix + relative, out var entry))
                {
                    entry = provider[Path.GetFileName(path)].SingleOrDefault() ?? throw new InvalidDataException(UpdateMessages.Asset + relative);
                }

                string old = Hash(path);
                entry.ExtractToFile(path, true);
                string hash = Hash(path);
                if (path.EndsWith(".beam", StringComparison.Ordinal))
                {
                    modules.Add(entry.Name);
                    beams++;
                }

                if (replacements.TryGetValue(old, out string? other) && other != hash)
                {
                    throw new InvalidDataException(UpdateMessages.Asset + relative);
                }

                replacements[old] = hash;
                files.Add(new JsonObject
                {
                    ["Path"] = entry.FullName,
                    ["Target"] = Path.GetRelativePath(Candidate, path).Replace('\\', '/'),
                    ["Sha256"] = hash
                });
            }

            if (!Regex.IsMatch(File.ReadAllText(descriptor), "\\{\\s*vsn\\s*,\\s*\"" + Regex.Escape(versions[name]) + "\""))
            {
                throw new InvalidDataException(UpdateMessages.Asset + descriptor);
            }

            foreach (string module in provider.SelectMany(g => g).Where(e => e.FullName.StartsWith(prefix + "ebin/", StringComparison.Ordinal)
                         && e.Name.EndsWith(".beam", StringComparison.Ordinal)).Select(e => e.Name).Except(modules))
            {
                review.Add("unpackaged: " + prefix + module);
            }
        }

        string inventory = Path.Combine(output, "import.json");
        Save(inventory, files);
        report["imported"] = files.Count;
        report["beams"] = beams;
        report["importSha256"] = Hash(inventory);
        foreach (string path in Directory.GetFiles(Path.Combine(Candidate, Original), "*.json", SearchOption.AllDirectories))
        {
            if (path.Replace('\\', '/').Contains("/Variants/", StringComparison.Ordinal))
            {
                review.Add("variant: " + Path.GetRelativePath(Candidate, path).Replace('\\', '/'));
                continue;
            }

            string text = Regex.Replace(File.ReadAllText(path), @"[a-fA-F0-9]{64}", m => replacements.GetValueOrDefault(m.Value.ToUpperInvariant(), m.Value));
            text = text.Replace(OldCommit, Commit, StringComparison.Ordinal).Replace(OldTag, tag, StringComparison.Ordinal);
            var node = JsonNode.Parse(text)!;
            if (node is JsonObject obj && obj["Application"] is JsonNode app)
            {
                string name = app.ToString().Split('-')[0];
                if (obj.ContainsKey("ReleaseUrl"))
                {
                    obj["ReleaseUrl"] = ReleaseUrl;
                    obj["ArchiveSha256"] = digest;
                    obj[obj.ContainsKey("Version") ? "Version" : "ApplicationVersion"] = versions[name];
                }
                else
                {
                    text = text.Replace(app.ToString(), name + "-" + versions[name], StringComparison.Ordinal);
                    obj = JsonNode.Parse(text)!.AsObject();
                }

                if (obj.Remove("ExecutionManifestSha256"))
                {
                    obj["CandidateImportSha256"] = report["importSha256"]!.ToString();
                }

                Save(path, obj);
            }
            else
            {
                File.WriteAllText(path, text);
            }
        }

        review.Add("Re-admit execution manifest, stdlib variants, generated-source classifications and dependency lists.");
    }

    private void Generate(Dictionary<string, ZipArchiveEntry> entries)
    {
        string recipes = Path.Combine(Candidate, Recipes);
        string metadata = Path.Combine(recipes, "sources.json");
        var sources = JsonNode.Parse(File.ReadAllBytes(metadata))!;
        var inputs = sources["inputs"]!.AsObject();
        string generator = Path.Combine(Candidate, Passes);
        string[] manifests = ["inputs.sha256", "asn1.sha256"];
        string[] paths = manifests.SelectMany(file => File.ReadLines(Path.Combine(generator, file)))
            .Select(line => line.Split("  ")[1]).Where(p => p.StartsWith("source/", StringComparison.Ordinal))
            .Select(p => p["source/".Length..]).Concat(inputs.Select(p => p.Key))
            .Append("erts/emulator/beam/atom.names").Append("erts/emulator/beam/bif.tab").Distinct().ToArray();
        string subset = Path.Combine(output, "sources.zip");
        Git(["archive", "--format=zip", "--output=" + subset, Commit, "--", .. paths]);
        ZipFile.ExtractToDirectory(subset, Source);
        foreach ((string path, var data) in inputs)
        {
            string dest = Path.Combine(recipes, data!["file"]!.ToString());
            File.Copy(Path.Combine(Source, path), dest, true);
            data["sha256"] = Hash(dest).ToLowerInvariant();
        }

        sources["otp"] = Commit;
        Save(metadata, sources);
        report["recipes"] = inputs.Count;
        foreach (string file in manifests)
        {
            var lines = new List<string>();
            foreach (string line in File.ReadLines(Path.Combine(generator, file)))
            {
                string path = line.Split("  ")[1];
                string dest = Path.Combine(output, file + ".inputs", path);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (path.StartsWith("source/", StringComparison.Ordinal))
                {
                    File.Copy(Path.Combine(Source, path["source/".Length..]), dest);
                }
                else
                {
                    string name = Path.GetFileName(path);
                    string app = name switch
                    {
                        "file.hrl" => "kernel",
                        "beam_opcodes.erl" or "beam_opcodes.hrl" => "compiler",
                        _ => file == "asn1.sha256" ? "asn1" : "stdlib"
                    };
                    entries[AppRoot(app) + (app == "kernel" ? "include/" : "src/") + name].ExtractToFile(dest);
                }

                byte[] bytes = Encoding.UTF8.GetBytes(File.ReadAllText(dest).ReplaceLineEndings("\n"));
                lines.Add(Convert.ToHexStringLower(SHA256.HashData(bytes)) + "  " + path);
            }

            report[file] = lines.Count;
            File.WriteAllText(Path.Combine(generator, file), string.Join('\n', lines) + "\n");
        }

        foreach (string file in Directory.GetFiles(generator, "*.cs"))
        {
            File.WriteAllText(file, File.ReadAllText(file).Replace(OldTag, tag, StringComparison.Ordinal));
        }

        foreach (string path in new[]
        {
            "tools/Build/Erlang.Tool/Inventory.cs",
            "tools/Build/Erlang.BeamBuild/BeamBuildNames.cs",
            "tools/Build/Erlang.BeamBuild/BeamOfficialReleaseNames.cs",
            "src/Runtime/Erlang.Runtime.Core/Execution/Beam/BeamWire.cs"
        })
        {
            string file = Path.Combine(Candidate, path);
            string text = File.ReadAllText(file).Replace(OldCommit, Commit, StringComparison.Ordinal)
                .Replace(OldTag[4..], tag[4..], StringComparison.Ordinal);
            File.WriteAllText(file, text);
        }

        string emission = Path.Combine(Candidate, "src/Compiler/Erlang.Compiler/Compilation/Assembly/BeamEmissionFormat.cs");
        string previousVersion = Versions(Git("show", OldCommit + ":otp_versions.table"), OldTag)["compiler"];
        string oldDefinition = "const string CompilerVersion = \"" + previousVersion + "\"";
        string newDefinition = "const string CompilerVersion = \"" + versions["compiler"] + "\"";
        string format = File.ReadAllText(emission);
        if (!format.Contains(oldDefinition, StringComparison.Ordinal))
        {
            throw new InvalidDataException(UpdateMessages.Asset + emission);
        }

        File.WriteAllText(emission, format.Replace(oldDefinition, newDefinition, StringComparison.Ordinal));
        report["compilerVersion"] = versions["compiler"];
        Console.WriteLine("Imported " + report["beams"] + " BEAM images. Building the pass generator.");
        Run(
            output,
            "dotnet",
            "build",
            generator,
            "-m:1"
        );
        string dll = Path.Combine(generator, "bin/Debug/net10.0/Erlang.CompilerPasses.dll");
        string passes = Path.Combine(Candidate, "src/Compiler/Erlang.Compiler/Compilation/Passes");
        foreach (string file in manifests)
        {
            string destination = Path.Combine(passes, file == "asn1.sha256" ? "Asn1/Generated" : "Generated");
            string saved = Path.Combine(output, file + ".previous");
            Directory.Move(destination, saved);
            string[] extra = file == "asn1.sha256" ? ["--asn1"] : [];
            report[file + ".result"] = Run(output, "dotnet", [dll, Path.Combine(output, file + ".inputs"), destination, .. extra]);
            Console.WriteLine(report[file + ".result"]);
            if (file == "inputs.sha256")
            {
                File.Copy(Path.Combine(saved, "PassBootAtoms.g.cs"), Path.Combine(destination, "PassBootAtoms.g.cs"));
            }
        }

        string atoms = Path.Combine(Candidate, "src/Runtime/Erlang.Terms/Values/Atoms/ErlangPrimordialAtomNames.cs");
        File.Move(atoms, Path.Combine(output, "atoms.previous"));
        Run(
            output,
            "dotnet",
            dll,
            "--primordial-atoms",
            Path.Combine(Source, "erts/emulator/beam"),
            atoms
        );
        review.Add("Re-capture boot atoms and Windows build profile, refresh fixtures, native providers and CI pins.");
        Run(
            output,
            "dotnet",
            "build",
            Path.Combine(Candidate, "src/Compiler/Erlang.Compiler"),
            "-m:1",
            "--no-restore"
        );
        report["compilerBuilt"] = true;
        string tool = Path.Combine(Candidate, "tools/Build/Erlang.Tool");
        Run(
            output,
            "dotnet",
            "build",
            tool,
            "-m:1"
        );
        string inventory = Path.Combine(output, "inventory");
        Run(
            output,
            "dotnet",
            Path.Combine(tool, "bin/Debug/net10.0/Erlang.Tool.dll"),
            "inventory",
            otp,
            inventory
        );
        var current = JsonNode.Parse(File.ReadAllBytes(Path.Combine(inventory, "otp-inventory.json")))!;
        var old = JsonNode.Parse(Run(
            ".",
            "git",
            "show",
            report["project"] + ":docs/otp-inventory.json"
        ))!;
        var before = Exports(old);
        var after = Exports(current);
        var api = new JsonObject
        {
            ["added"] = JsonSerializer.SerializeToNode(after.Except(before).Order(StringComparer.Ordinal)),
            ["removed"] = JsonSerializer.SerializeToNode(before.Except(after).Order(StringComparer.Ordinal))
        };
        Save(Path.Combine(output, "exports.json"), api);
        report["modules"] = current["Modules"]!.AsArray().Count;
        report["added"] = api["added"]!.AsArray().Count;
        report["removed"] = api["removed"]!.AsArray().Count;
    }

    private static HashSet<string> Exports(JsonNode inventory)
    {
        return inventory["Modules"]!.AsArray()
            .SelectMany(m => m!["Exports"]!.AsArray().Select(f => m["Name"] + ":" + f!["Name"] + "/" + f["Arity"]))
            .ToHashSet(StringComparer.Ordinal);
    }
}
