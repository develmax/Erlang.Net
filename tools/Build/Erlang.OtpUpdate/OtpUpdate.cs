using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal sealed partial class OtpUpdate
{
    private const string Official = "https://github.com/erlang/otp";
    private const string Pin = "reference-baseline.json";
    private const string Passes = "tools/Compiler/Erlang.CompilerPasses";
    private const string Recipes = "tools/Validation/Erlang.BeamCorpus/Inputs/recipes";
    private const string Original = "src/Otp/Original";
    private readonly JsonNode baseline = JsonNode.Parse(File.ReadAllBytes(Pin))!;
    private readonly JsonObject report = new();
    private readonly string tag;
    private string otp;
    private readonly string output;
    private string Candidate => Path.Combine(output, "candidate");
    private string Commit => report["commit"]!.ToString();
    private string OldTag => baseline["tag"]!.ToString();
    private string OldCommit => baseline["commit"]!.ToString();
    private Dictionary<string, string> versions = new();
    private readonly List<string> review = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Default) { WriteIndented = true };

    internal OtpUpdate(string version, string repository, string directory)
    {
        tag = "OTP-" + version;
        otp = Path.GetFullPath(repository);
        output = Path.GetFullPath(directory);
        if (Path.Exists(output) || Inside(output, otp) || Inside(output, Environment.CurrentDirectory))
        {
            throw new IOException(UpdateMessages.Existing);
        }
    }

    private static bool Inside(string path, string root)
    {
        string relative = Path.GetRelativePath(root, path);

        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static string Run(string workingDirectory, string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        string result = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(UpdateMessages.Failed + executable + " " + string.Join(' ', arguments) + "\n" + result);
        }

        return result.TrimEnd();
    }

    private string Git(params string[] args) => Run(otp, "git", args);

    private static Dictionary<string, string> Versions(string table, string release)
    {
        string line = table.Split('\n').Single(row => row.StartsWith(release + " ", StringComparison.Ordinal));

        return Regex.Matches(line, @"\b([a-z][a-z0-9_]*)-([0-9.]+)\b")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    }

    private static void Save(string path, JsonNode value) => File.WriteAllText(path, value.ToJsonString(Json) + "\n");

    internal void Analyze()
    {
        if (otp == Path.GetFullPath("official"))
        {
            otp = Path.Combine(output, "otp.git");
            Directory.CreateDirectory(output);
            Run(
                output,
                "git",
                "init",
                "--bare",
                otp
            );
            Git(
                "remote",
                "add",
                "origin",
                Official
            );
            Git("config", "remote.origin.promisor", "true");
            Git("config", "remote.origin.partialclonefilter", "blob:none");
            string targetRef = "refs/tags/" + tag;
            Git(
                "fetch",
                "--no-tags",
                "--filter=blob:none",
                "origin",
                targetRef + ":" + targetRef
            );
            string[] releases = Git("show", targetRef + ":otp_versions.table").Split('\n')
                .Select(row => row.Split(' ')[0]).TakeWhile(t => t != OldTag).Skip(1)
                .Where(t => Regex.IsMatch(t, @"^OTP-\d+(\.\d+)*$")).Append(OldTag)
                .Select(t => "refs/tags/" + t + ":refs/tags/" + t).ToArray();
            Git(["fetch", "--no-tags", "--filter=blob:none", "origin", .. releases]);
        }

        string commit = Git("rev-parse", "--verify", "refs/tags/" + tag + "^{commit}");
        if (baseline["repository"]!.ToString() != Official ||
            Git("rev-parse", "--verify", "refs/tags/" + OldTag + "^{commit}") != OldCommit ||
            commit == OldCommit || Git("show", commit + ":OTP_VERSION") != tag[4..])
        {
            throw new InvalidDataException(UpdateMessages.WrongPin);
        }

        Git(
            "merge-base",
            "--is-ancestor",
            OldCommit,
            commit
        );
        var before = Versions(Git("show", OldCommit + ":otp_versions.table"), OldTag);
        string table = Git("show", commit + ":otp_versions.table");
        versions = Versions(table, tag);
        var apps = Directory.GetFiles(Original, "*.app", SearchOption.AllDirectories)
            .Where(p => !p.Replace('\\', '/').Contains("/obj/") && !p.Replace('\\', '/').Contains("/bin/"))
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p), p => p);
        report["baseline"] = baseline.DeepClone();
        report["tag"] = tag;
        report["commit"] = commit;
        report["project"] = Run(
            ".",
            "git",
            "rev-parse",
            "HEAD"
        );
        report["promotionReady"] = false;
        report["applications"] = JsonSerializer.SerializeToNode(before.Keys.Union(versions.Keys).Order(StringComparer.Ordinal)
            .Select(name => new
            {
                name,
                from = before.GetValueOrDefault(name),
                to = versions.GetValueOrDefault(name),
                path = apps.GetValueOrDefault(name)?.Replace('\\', '/')
            }));

        Directory.CreateDirectory(output);
        report["sdkUsed"] = Run(output, "dotnet", "--version");
        string diff = Git(
            "diff",
            "--no-renames",
            "--name-status",
            OldCommit,
            commit
        );
        File.WriteAllText(Path.Combine(output, "paths.tsv"), diff + "\n");
        report["paths"] = diff.Split('\n').Length;
        var steps = new JsonArray();
        string previous = OldCommit;
        foreach (string release in table.Split('\n').Select(line => line.Split(' ')[0])
                     .TakeWhile(t => t != OldTag).Where(t => Regex.IsMatch(t, @"^OTP-\d+(\.\d+)*$")).Reverse())
        {
            string id = Git("rev-parse", "--verify", "refs/tags/" + release + "^{commit}");
            Git(
                "merge-base",
                "--is-ancestor",
                previous,
                id
            );
            Git(
                "merge-base",
                "--is-ancestor",
                id,
                commit
            );
            string changes = Git(
                "diff",
                "--name-status",
                previous,
                id
            );
            File.WriteAllText(Path.Combine(output, release + ".tsv"), changes + "\n");
            steps.Add(new JsonObject { ["tag"] = release, ["commit"] = id, ["release"] = Official + "/releases/tag/" + release });
            previous = id;
        }

        if (previous != commit)
        {
            throw new InvalidDataException(UpdateMessages.WrongPin);
        }

        report["steps"] = steps;
        Save(Path.Combine(output, "analysis.json"), report);
        string contracts = Git(
            "diff",
            OldCommit,
            commit,
            "--",
            "erts/emulator/beam/bif.tab",
            "lib/compiler/src/genop.tab",
            "erts/emulator/beam/erl_nif.h",
            "erts/emulator/beam/erl_driver.h",
            "lib/*/src/*.app.src",
            "lib/*/src/*.appup.src"
        );
        File.WriteAllText(Path.Combine(output, "contracts.diff"), contracts + "\n");
        string exports = Git(
            "diff",
            "-U0",
            OldCommit,
            commit,
            "--",
            "lib/*/src/*.erl",
            "erts/preloaded/src/*.erl"
        );
        File.WriteAllText(Path.Combine(output, "modules.diff"), exports + "\n");
        string pins = Run(
            ".",
            "git",
            "grep",
            "-l",
            "-F",
            "-e",
            OldTag[4..],
            "-e",
            OldCommit,
            "HEAD",
            "--",
            ".github",
            "tools",
            "src",
            "tests"
        );
        File.WriteAllText(Path.Combine(output, "pins.txt"), pins + "\n");
        foreach (string name in before.Keys.Except(versions.Keys).Concat(versions.Keys.Except(before.Keys)))
        {
            review.Add("application set: " + name);
        }

        review.AddRange(diff.Split('\n').Where(line => Regex.IsMatch(line, @"\t(erts/|.*(genop\.tab|\.appup\.src|\.app\.src|\.license|/vsn\.mk)$)")));
    }

    internal void Finish()
    {
        report["review"] = JsonSerializer.SerializeToNode(review);
        report["promotionReady"] = false;
        Save(Path.Combine(output, "report.json"), report);
        Console.WriteLine(output);
        Console.WriteLine(UpdateMessages.Review);
    }
}
