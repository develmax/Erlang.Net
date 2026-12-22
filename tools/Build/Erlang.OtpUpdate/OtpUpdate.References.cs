using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private static void References(
        string root,
        string work,
        string source,
        string installation,
        string commit,
        ZipArchiveEntry[] files
    )
    {
        string scope = Path.Combine(root, Reference);
        Directory.CreateDirectory(scope);
        var pins = new JsonObject();
        var timings = new JsonArray();
        foreach (var file in files.Where(f => f.FullName.EndsWith(".beam", StringComparison.Ordinal)).OrderBy(f => f.FullName, StringComparer.Ordinal))
        {
            using var data = file.Open();
            string hash = Convert.ToHexStringLower(SHA256.HashData(data));
            pins.Add(file.FullName, new JsonObject { ["otp"] = hash });
            timings.Add(new JsonObject { ["Beam"] = file.FullName, ["Milliseconds"] = Math.Max(1, file.Length / 1000.0) });
        }

        Check(pins.Count > 0, scope);
        File.WriteAllText(Path.Combine(scope, "all.txt"), string.Join('\n', pins.Select(p => p.Key)) + "\n");
        Save(Path.Combine(scope, "independent-images.json"), pins);
        Save(Path.Combine(scope, "schedule.json"), new JsonObject { ["Estimate"] = "image size (KB)", ["Modules"] = timings });
        string names = File.Exists(Path.Combine(Reference, "inputs.json")) ? Reference : LegacyScope;
        var inputs = JsonNode.Parse(Run(
            ".",
            "git",
            "show",
            "HEAD:" + names + "/inputs.json"
        ))!;
        string[] paths = inputs["headers"]!.AsObject().Select(p => p.Key).ToArray();
        string zip = Path.Combine(work, "headers.zip");
        Run(source, "git", ["archive", "--format=zip", "--output=" + zip, commit, "--", .. paths]);
        string headers = Path.Combine(work, "headers");
        ZipFile.ExtractToDirectory(zip, headers);
        string generated = Path.Combine(work, "public-key");
        Directory.CreateDirectory(generated);
        string recipe = Regex.Replace(File.ReadAllText(Path.Combine(root, Recipes, "lib__public_key__asn1__Makefile.mk")), @"\\\r?\n", " ");

        string[] List(string key)
        {
            string match = Regex.Match(recipe, "(?m)^" + key + @"\s*=\s*(.+)$").Groups[1].Value;
            Check(match.Length > 0, key);

            return match.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        }

        string schema = Path.Combine(Directory.GetDirectories(Path.Combine(installation, "lib"), "public_key-*").Single(), "asn1");
        Run(
            schema,
            Path.Combine(installation, "bin/erlc.exe"),
            [.. List("ASN_FLAGS"), "-o", generated, .. List("ASN_MODULES").Select(m => m + ".asn1")]
        );
        var publicKey = Directory.GetFiles(generated, "*.hrl").ToDictionary(f => Path.GetFileName(f), Hash);
        Check(publicKey.Count > 0, schema);
        Save(
            Path.Combine(scope, "inputs.json"),
            new JsonObject
            {
                ["otp"] = commit,
                ["headers"] = JsonSerializer.SerializeToNode(paths.ToDictionary(p => p, p => Hash(Path.Combine(headers, p)))),
                ["publicKey"] = JsonSerializer.SerializeToNode(publicKey)
            }
        );

        foreach (string name in new[] { "Prepare-ReleaseInputs.ps1", "verify-release.py", "test-release-hashes.py", "verify-managed.py" })
        {
            string file = Path.Combine(root, Corpus, name);
            string text = File.ReadAllText(file).Replace(LegacyScope, Reference, StringComparison.Ordinal);
            text = Regex.Replace(text, @"(?m)^TIMINGS = .*", "TIMINGS = SCOPE / 'schedule.json'");
            text = Regex.Replace(text, @"\b1366\b", pins.Count.ToString());
            File.WriteAllText(file, text);
        }

        string verifier = Path.Combine(root, Corpus, "verify-release.py");
        Run(
            work,
            "py",
            "-3",
            "-B",
            Path.Combine(root, Corpus, "test-release-hashes.py")
        );
        string check = Path.Combine(work, "admission");
        Directory.CreateDirectory(check);
        Run(
            work,
            "py",
            "-3",
            "-B",
            verifier,
            "before",
            installation,
            check,
            "0"
        );
        Run(
            work,
            "pwsh",
            "-NoProfile",
            "-File",
            Path.Combine(root, Corpus, "Prepare-ReleaseInputs.ps1"),
            "-Installation",
            installation,
            "-OtpRepository",
            source,
            "-Work",
            check
        );
    }

    private static void BootAtoms(string work, string installation, string run)
    {
        string root = Path.Combine(work, "repo");
        var receipt = Read(work, "prepared.json");
        string expected = Field(receipt, "tag")[4..];
        var report = Read(run, "report.json");
        Check(Field(report, "OtpVersion") == expected, run);
        var boot = File.ReadLines(Path.Combine(root, Boot)).Select(line => Regex.Match(line, @"^\s+// (\w+)$"))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var inputs = report["Modules"]!.AsArray();
        Check(
            inputs.Count > 0 && inputs.Count == boot.Count &&
            boot.SetEquals(inputs.Select(row => Path.GetFileNameWithoutExtension(Field(row!, "Beam")))),
            run
        );
        foreach (var entry in report["Modules"]!.AsArray())
        {
            string name = Field(entry!, "Beam");
            string generated = Path.Combine(run, "report.json.generated", name);
            Check(Inside(Path.GetFullPath(generated), run) && File.Exists(generated) && Field(entry!, "Status") is "Equal" or "Different", name);
        }

        string make = Directory.GetFiles(Path.Combine(installation, "lib"), "systools_make.erl", SearchOption.AllDirectories).Single();
        string outputFile = Path.Combine(work, "boot-" + Guid.NewGuid().ToString("N") + ".cs");
        Run(
            work,
            "dotnet",
            "build",
            Path.Combine(root, Passes),
            "-m:1",
            "-c",
            "Release"
        );
        Run(
            work,
            "dotnet",
            Path.Combine(root, Generator.Replace("/Debug/", "/Release/", StringComparison.Ordinal)),
            "--boot-atoms",
            make,
            outputFile,
            Path.Combine(run, "report.json")
        );
        string destination = Path.Combine(root, Boot);
        bool stable = Hash(outputFile) == Hash(destination);
        File.Copy(outputFile, destination, true);
        Save(
            Path.Combine(work, "boot.json"),
            new JsonObject
            {
                ["input"] = Hash(Path.Combine(run, "report.json")),
                ["sha256"] = Hash(destination),
                ["stable"] = stable
            }
        );
        Console.WriteLine(Hash(destination));
    }
}
