using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private const string Corpus = "tools/Validation/Erlang.BeamCorpus";
    private const string Reference = Corpus + "/Baseline";
    private const string Boot = "src/Compiler/Erlang.Compiler/Compilation/Passes/Generated/PassBootAtoms.g.cs";
    private const string Provider = "tools/prepare-regex-provider.ps1";
    private const string RuntimeRegex = "src/Runtime/Erlang.Runtime.Core/Native/Regex/";
    private const string LegacyScope = "docs/validation/part-2593-compiler-passes/corpus";
    private const string Generator = Passes + "/bin/Debug/net10.0/Erlang.CompilerPasses.dll";
    private const string Driver = Corpus + "/bin/Release/net10.0/Erlang.BeamCorpus.dll";

    internal static int Automate(string[] args)
    {
        switch (args)
        {
            case ["prepare", var stage, var source, var zip, var metadata, var work]:
                Prepare(
                    Path.GetFullPath(stage),
                    Path.GetFullPath(source),
                    Path.GetFullPath(zip),
                    Path.GetFullPath(metadata),
                    Fresh(work)
                );
                break;
            case ["contracts", var folder, var source]:
                Contracts(Path.GetFullPath(folder), Path.GetFullPath(source));
                break;
            case ["refresh", var folder]:
                BindRuntime(Path.GetFullPath(folder));
                break;
            case ["boot", var folder, var installation, var run]:
                BootAtoms(Path.GetFullPath(folder), Path.GetFullPath(installation), Path.GetFullPath(run));
                break;
            case ["compare", var folder, var beam, var managed, var result]:
                Compare(
                    Path.GetFullPath(folder),
                    Path.GetFullPath(beam),
                    Path.GetFullPath(managed),
                    Fresh(result)
                );
                break;
            case ["queues", var folder, var output]:
                Queues(Path.GetFullPath(folder), Fresh(output));
                break;
            case ["profiles", var folder, var target, var control, var output, .. var extra] when extra.Length <= 1:
                Profiles(
                    Path.GetFullPath(folder),
                    Path.GetFullPath(target),
                    Path.GetFullPath(control),
                    Fresh(output),
                    extra.Length == 1 ? Path.GetFullPath(extra[0]) : null
                );
                break;
            case ["package", var folder]:
                Package(Path.GetFullPath(folder));
                break;
            case ["apply" or "rollback", var folder, var checkout]:
                Transfer(Path.GetFullPath(folder), Path.GetFullPath(checkout), args[0] == "rollback");
                break;
            default:
                throw new ArgumentException(UpdateMessages.Commands);
        }

        return 0;
    }

    private static string Fresh(string path)
    {
        string full = Path.GetFullPath(path);
        if (Path.Exists(full) || Inside(full, Environment.CurrentDirectory))
        {
            throw new IOException(UpdateMessages.Existing);
        }

        Directory.CreateDirectory(full);

        return full;
    }

    private static JsonNode Read(string root, string file) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(root, file)))!;

    private static string Field(JsonNode node, string key) => node[key]?.ToString() ?? throw new InvalidDataException(UpdateMessages.Asset + key);

    private static void Check(bool valid, string input)
    {
        if (!valid)
        {
            throw new InvalidDataException(UpdateMessages.Asset + input);
        }
    }

    private static void Prepare(
        string stage,
        string source,
        string zip,
        string metadata,
        string work
    )
    {
        var receipt = Read(stage, "report.json");
        string target = Field(receipt, "tag");
        string commit = Field(receipt, "commit");
        var pin = Read(".", Pin);
        string old = Field(pin, "tag");
        string previous = Field(pin, "commit");
        string archiveHash = Hash(zip);
        Check(
            receipt["compilerBuilt"]!.GetValue<bool>() && previous == Field(receipt["baseline"]!, "commit") &&
            commit == Run(
                source,
                "git",
                "rev-parse",
                "--verify",
                "refs/tags/" + target + "^{commit}"
            ) &&
            archiveHash == Field(receipt, "archive"),
            Pin
        );
        var release = JsonNode.Parse(File.ReadAllBytes(metadata))!;
        var asset = release["assets"]!.AsArray().Single(item => Field(item!, "browser_download_url") == Field(receipt, "url"))!;
        Check(
            Field(release, "tag_name") == target && !release["draft"]!.GetValue<bool>() && !release["prerelease"]!.GetValue<bool>()
            && Field(asset, "digest") == "sha256:" + archiveHash.ToLowerInvariant(),
            metadata
        );
        string from = Path.Combine(stage, "candidate");
        string root = Path.Combine(work, "repo");
        string head = Run(
            ".",
            "git",
            "rev-parse",
            "HEAD"
        );
        Run(
            ".",
            "git",
            "clone",
            "--shared",
            "--no-checkout",
            "--quiet",
            ".",
            root
        );
        Run(
            root,
            "git",
            "sparse-checkout",
            "set",
            "--cone",
            ".github",
            "src",
            "tools",
            "tests",
            "licenses",
            "examples",
            "benchmarks",
            "build"
        );
        Run(
            root,
            "git",
            "checkout",
            "--quiet",
            "--detach",
            head
        );
        Run(
            root,
            "git",
            "remote",
            "remove",
            "origin"
        );
        Check(Hash(Path.Combine(root, Pin)) == Hash(Pin), Pin);

        string Dest(string relative) => Path.Combine(root, relative);
        Check(Hash(Path.Combine(stage, "import.json")) == Field(receipt, "importSha256"), "import.json");
        foreach (var item in Read(stage, "import.json").AsArray())
        {
            string file = Field(item!, "Target");
            Check(Inside(Path.GetFullPath(file, from), from) && Hash(Path.Combine(from, file)) == Field(item!, "Sha256"), file);
        }

        foreach (string folder in new[] { Original, Recipes, Passes, "src/Compiler/Erlang.Compiler/Compilation/Passes/Generated",
                     "src/Compiler/Erlang.Compiler/Compilation/Passes/Asn1/Generated" })
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(from, folder), "*", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(from, path).Replace('\\', '/');
                if (name.Split('/').Any(part => part is "bin" or "obj") && folder == Passes)
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(Dest(name))!);
                File.Copy(path, Dest(name), true);
            }
        }

        foreach (string file in new[] { Pin, "src/Runtime/Erlang.Terms/Values/Atoms/ErlangPrimordialAtomNames.cs",
                     "src/Compiler/Erlang.Compiler/Compilation/Assembly/BeamEmissionFormat.cs" })
        {
            File.Copy(Path.Combine(from, file), Dest(file), true);
        }

        foreach (string dir in new[] { "Generated", "Asn1/Generated" })
        {
            string path = "src/Compiler/Erlang.Compiler/Compilation/Passes/" + dir;
            foreach (string file in Directory.GetFiles(Dest(path), "*.cs", SearchOption.AllDirectories))
            {
                if (!File.Exists(Path.Combine(from, Path.GetRelativePath(root, file))))
                {
                    File.Delete(file);
                }
            }
        }

        var before = Versions(Run(
            source,
            "git",
            "show",
            previous + ":otp_versions.table"
        ), old);
        var after = Versions(Run(
            source,
            "git",
            "show",
            commit + ":otp_versions.table"
        ), target);
        using var archive = ZipFile.OpenRead(zip);
        var files = archive.Entries.Where(entry => entry.Name.Length > 0).ToArray();
        string image = "erts-" + after["erts"] + "/bin/beam.smp.dll";
        using var stream = archive.GetEntry(image)!.Open();
        string imageHash = Convert.ToHexString(SHA256.HashData(stream));
        string script = File.ReadAllText(Dest(Provider));

        string Match(string pattern)
        {
            var value = Regex.Match(script, pattern).Groups[1].Value;
            Check(value.Length > 0, pattern);

            return value;
        }

        var changes = new Dictionary<string, string>
        {
            [previous] = commit,
            [old[4..]] = target[4..],
            ["erts-" + before["erts"] + "/"] = "erts-" + after["erts"] + "/",
            [Match(@"archiveHash = '([A-F0-9]+)'")] = archiveHash,
            [Match(@"imageHash = '([A-F0-9]+)'")] = imageHash,
            [Match(@"Length -ne (\d+)")] = new FileInfo(zip).Length.ToString(),
            [Match(@"Entries.Count -ne (\d+)")] = archive.Entries.Count.ToString(),
            [Match(@"files.Count -ne (\d+)")] = files.Length.ToString(),
            [Match(@"PublisherAssetId = (\d+)")] = Field(asset, "id")
        };

        string Rewrite(string value)
        {
            foreach ((string key, string replacement) in changes)
            {
                value = value.Replace(key, replacement, StringComparison.Ordinal);
            }

            return value;
        }

        File.WriteAllText(Dest(Provider), Rewrite(script));
        string provider = Dest("artifacts/library376-official-compiler");
        Directory.CreateDirectory(provider);
        string assetName = Field(asset, "name");
        Check(assetName == "otp_win64_" + target[4..] + ".zip" && Path.GetFileName(assetName) == assetName, assetName);
        File.Copy(zip, Path.Combine(provider, assetName));
        Run(
            work,
            "pwsh",
            "-NoProfile",
            "-File",
            Dest(Provider),
            "-Repository",
            root
        );
        string installation = Path.Combine(provider, "installed");
        string engine = Run(
            work,
            Path.Combine(installation, "bin/erl.exe"),
            "+S",
            "2",
            "-noshell",
            "-eval",
            "io:format(\"~s\",[re:version()]),halt()."
        );
        Check(Regex.IsMatch(engine, @"^\d+\.\d+ \d{4}-\d{2}-\d{2}$"), engine);
        string protocol = Dest(RuntimeRegex + "ReProtocolNames.cs");
        string priorEngine = Regex.Match(File.ReadAllText(protocol), "EngineVersion = \"([^\"]+)\"").Groups[1].Value;
        var touched = new JsonArray();
        foreach (string name in Run(
            root,
            "git",
            "ls-files",
            ".github/workflows",
            "tools",
            "src/Runtime",
            "tests/Erlang.Tests/Runtime/Native/Regex"
        )
                     .Split('\n'))
        {
            if (name == Provider || name.EndsWith("/OriginalOtpDefects.cs", StringComparison.Ordinal) ||
                !Regex.IsMatch(name, @"\.(cs|ps1|py|yml|yaml|sh)$") ||
                name.Contains("/golden/", StringComparison.Ordinal) || name.StartsWith("tools/Build/Erlang.OtpUpdate/", StringComparison.Ordinal))
            {
                continue;
            }

            string text = File.ReadAllText(Dest(name));
            string next = name.StartsWith(RuntimeRegex, StringComparison.Ordinal) || name.EndsWith("/RegexNativeNames.cs", StringComparison.Ordinal)
                ? Rewrite(text).Replace(priorEngine, engine, StringComparison.Ordinal).Replace("\"erts-" + before["erts"] + "\"", "\"erts-" + after["erts"] + "\"", StringComparison.Ordinal)
                : name.StartsWith("src/Runtime/", StringComparison.Ordinal) && !name.EndsWith("/BeamWire.cs", StringComparison.Ordinal)
                    ? text : text.Replace(previous, commit, StringComparison.Ordinal).Replace(old[4..], target[4..], StringComparison.Ordinal);
            if (text != next)
            {
                File.WriteAllText(Dest(name), next);
                touched.Add(name);
            }
        }

        var admission = Read(provider, "official-admission.json");
        foreach (string file in Directory.GetFiles(Dest(Original), "provenance.json", SearchOption.AllDirectories))
        {
            var obj = JsonNode.Parse(File.ReadAllBytes(file))!.AsObject();
            if (obj.Remove("CandidateImportSha256"))
            {
                obj["ExecutionManifestSha256"] = Field(admission, "ExecutionManifestSha256");
                Save(file, obj);
            }
        }

        References(
            root,
            work,
            source,
            installation,
            commit,
            files
        );
        Save(
            Path.Combine(work, "prepared.json"),
            new JsonObject
            {
                ["head"] = head,
                ["tag"] = target,
                ["commit"] = commit,
                ["archive"] = archiveHash,
                ["provider"] = imageHash,
                ["pcre"] = engine,
                ["files"] = files.Length,
                ["pins"] = touched
            }
        );
        BindRuntime(work);
        Contracts(work, source);
        Console.WriteLine(Path.Combine(work, "prepared.json"));
    }
}
