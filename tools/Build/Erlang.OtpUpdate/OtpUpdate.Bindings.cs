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

        var changes = new List<string>();
        ApplyReviewedChanges(root, Field(receipt, "pcre"), changes);
        string erlang = Path.Combine(root, erts, "Otp/src/erlang.erl");
        var lines = File.ReadAllLines(erlang);
        foreach (var (file, constant, signature) in new[]
        {
            ("tests/Erlang.Tests/Runtime/Native/Drivers/PortErrorStackNames.cs", "GeneralErrorLine", "error_with_info(Reason, Args) ->"),
            ("tests/Erlang.Tests/Runtime/Native/Drivers/PortErrorStackNames.cs", "BadOptionLine", "badarg_with_cause(Args, Cause) ->"),
            ("tests/Erlang.Tests/Compiler/Source/IntegerParseErrorMetadata.cs", "BadArgumentWithInfoLine", "badarg_with_info(Args) ->"),
            ("tests/Erlang.Tests/Compiler/Source/IntegerParseErrorMetadata.cs", "ErrorWithInfoLine", "error_with_info(Reason, Args) ->"),
            // NativeMetadataImageNames describes its own frozen BEAM, independent of the provider.
            ("Primitives/ErlangApplySourceLocation.cs", "FunctionApplyLine", "apply(Fun, Args) ->"),
            ("Primitives/ErlangClockSourceLocation.cs", "ConvertLine", "error_with_info(Reason, Args) ->"),
            ("Primitives/ErlangErrorHelperNames.cs", "BadArgumentWithInfoLine", "badarg_with_info(Args) ->"),
            ("Native/Drivers/PortErrorSourceLocationNames.cs", "ErrorWithInfoLine", "error_with_info(Reason, Args) ->"),
            ("Native/Drivers/PortErrorSourceLocationNames.cs", "BadArgumentWithCauseLine", "badarg_with_cause(Args, Cause) ->")
        })
        {
            int start = Enumerable.Range(0, lines.Length).Single(i => lines[i] == signature);
            Check(
                constant == "FunctionApplyLine"
                ? lines[start + 1].Trim() == "erlang:apply(Fun, Args)."
                : lines[start + 1].TrimStart().StartsWith("erlang:error(", StringComparison.Ordinal),
                signature
            );
            string relative = file.StartsWith("tests/", StringComparison.Ordinal) ? file : "src/Runtime/Erlang.Runtime.Core/" + file;
            string path = Path.Combine(root, relative);
            string before = File.ReadAllText(path);
            string pattern = "const int " + constant + @" = \d+;";
            Check(Regex.Count(before, pattern) == 1, relative);
            string after = Regex.Replace(before, pattern, $"const int {constant} = {start + 2};");
            if (before != after)
            {
                File.WriteAllText(path, after);
                changes.Add(relative);
            }
        }
        foreach (string project in Directory.EnumerateFiles(Path.Combine(root, "examples"), "*.csproj", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(project);
            string updated = Regex.Replace(
                text,
                """<ErlangLibrary\b[^>]*\bImage="([^"]+)"[^>]*\bSha256="([A-Fa-f0-9]{64})"[^>]*>""",
                match =>
            {
                string image = Path.GetFullPath(match.Groups[1].Value, Path.GetDirectoryName(project)!);
                Check(Inside(image, Path.Combine(root, Original)), image);
                string hash = Hash(image);
                string declared = match.Groups[2].Value;
                if (hash != declared)
                {
                    string path = Path.GetRelativePath(root, image);
                    Check(Hash(path) == declared, path);
                }

                return match.Value.Replace(declared, hash, StringComparison.Ordinal);
            }
            );
            if (updated != text)
            {
                File.WriteAllText(project, updated);
                changes.Add(Path.GetRelativePath(root, project).Replace('\\', '/'));
            }
        }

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

        // The string and unicode tests embed the selected original stdlib images.
        string labels = "tests/Erlang.Tests/Otp/Stdlib/String/StringBackendNames.cs";
        string initial = File.ReadAllText(Path.Combine(root, labels));
        string refreshed = initial;
        foreach (string module in new[] { "string", "unicode", "unicode_util" })
        {
            string relative = Original + "/Foundation/Erlang.Otp.Stdlib.Beam/Otp/" + module + ".beam";
            string prior = Hash(relative);
            string next = Hash(Path.Combine(root, relative));
            Check(initial.Contains(prior, StringComparison.Ordinal) || initial.Contains(next, StringComparison.Ordinal), labels);
            refreshed = refreshed.Replace(prior, next, StringComparison.Ordinal);
        }

        if (initial != refreshed)
        {
            File.WriteAllText(Path.Combine(root, labels), refreshed);
            changes.Add(labels);
        }

        const string internalImage = erts + "/Otp/ebin/erts_internal.beam";
        foreach (string file in new[] { "Otp/Stdlib/String/StringPatternAllocationNames.cs", "Runtime/Statistics/StatisticsTrapTestNames.cs" })
        {
            string path = "tests/Erlang.Tests/" + file;
            string input = File.ReadAllText(Path.Combine(root, path));
            string prior = Hash(internalImage);
            string next = Hash(Path.Combine(root, internalImage));
            Check(input.Contains(prior, StringComparison.Ordinal) || input.Contains(next, StringComparison.Ordinal), path);
            if (prior != next && input.Contains(prior, StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(root, path), input.Replace(prior, next, StringComparison.Ordinal));
                changes.Add(path);
            }
        }

        string report = Path.Combine(work, "runtime-bindings.json");
        if (File.Exists(report))
        {
            changes.AddRange(System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(report)) ?? []);
        }
        Save(
            report,
            new JsonArray(changes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(value => (JsonNode?)value).ToArray())
        );
    }
}
