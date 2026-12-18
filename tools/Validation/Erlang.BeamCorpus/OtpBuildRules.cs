using System.Collections.Concurrent;
using System.Text.RegularExpressions;

// Evaluate the assignments and conditionals that supply erlc arguments in
// the pinned tree. Never invoke a shell or execute a make recipe.
internal sealed class OtpBuildRules
{
    private static readonly ConcurrentDictionary<(string Directory, bool Local), OtpBuildRules> Cache = new();
    private const string Prefix = "OtpReleaseInputs.recipes.";
    private static readonly Regex Assignment = new(@"^(\w+)\s*(\+=|:=|\?=|=)\s*(.*)$");
    private static readonly Regex Reference = new(@"\$\(([^()]*)\)|\$\{(\w+)\}");
    private static readonly Lazy<Dictionary<string, string>> Sources = new(ReadSources);
    private static readonly Lazy<OtpBuildRules> Environment = new(() => new OtpBuildRules(Read("windows.build")));
    private readonly Dictionary<string, string> variables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> commands = new(StringComparer.Ordinal);
    private readonly HashSet<string> included = new(StringComparer.Ordinal);

    private static Dictionary<string, string> ReadSources()
    {
        var assembly = typeof(OtpBuildRules).Assembly;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(Prefix, StringComparison.Ordinal) || !resource.EndsWith(".mk", StringComparison.Ordinal))
            {
                continue;
            }

            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            result.Add(resource[Prefix.Length..^3].Replace("__", "/", StringComparison.Ordinal), reader.ReadToEnd());
        }

        return result;
    }

    private static string Read(string key) => Sources.Value[key];

    internal static string BuildTop(bool local) => Environment.Value.Get(local ? "PLATFORM_TOP" : "PREBUILD_TOP");

    internal static string Version(string app)
    {
        if (app == "erts")
        {
            return new OtpBuildRules(Read("erts/vsn.mk")).Get("VSN");
        }

        if (!Sources.Value.TryGetValue("lib/" + app + "/vsn.mk", out string? text)
            && !Sources.Value.TryGetValue(app + ".vsn", out text))
        {
            return "";
        }

        return new OtpBuildRules(text).Get(app.ToUpperInvariant() + "_VSN");
    }

    internal static string Compiler(bool local) => local ? Version("compiler") : Environment.Value.Get("PREBUILD_COMPILER_VSN");

    internal static bool Exists(string dir) => FileName(dir) is not null;

    private static string? FileName(string dir)
    {
        string path = dir + "/Makefile";
        if (Sources.Value.ContainsKey(path))
        {
            return path;
        }

        if (Sources.Value.ContainsKey(path + ".in"))
        {
            return path + ".in";
        }

        var segments = dir.Split('/');

        return segments is ["lib", var app, "src"] && Sources.Value.ContainsKey(app + ".vsn") ? app : null;
    }

    internal static string? InstalledDirectory(string directory)
    {
        if (Exists(directory))
        {
            return directory;
        }

        int slash = directory.IndexOf('/', "lib/".Length);
        if (slash < 0)
        {
            return null;
        }

        string root = directory[..slash];
        string install = "$(RELSYSDIR)" + directory[slash..] + "\"";
        foreach (var entry in Sources.Value)
        {
            if (entry.Key.StartsWith(root + "/", StringComparison.Ordinal) && entry.Key.Contains("/Makefile", StringComparison.Ordinal)
                && entry.Value.Contains(install, StringComparison.Ordinal))
            {
                return entry.Key[..entry.Key.LastIndexOf('/')];
            }
        }

        return null;
    }

    internal static OtpBuildRules Load(string directory, bool local) =>
        Cache.GetOrAdd((directory, local), input => Create(input.Directory, input.Local));

    private static OtpBuildRules Create(string directory, bool local)
    {
        var rules = new OtpBuildRules(Read("windows.build"));
        rules.variables["ERL_TOP"] = BuildTop(local);
        rules.variables["CURDIR"] = BuildTop(local) + "/" + directory;
        string key = FileName(directory) ?? throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
        rules.Parse(Read(key), directory);

        return rules;
    }

    internal OtpBuildRules(string source)
    {
        Parse(source, "");
    }

    internal string Get(string key) => Expand(variables.GetValueOrDefault(key, ""));

    internal string? Command(string module) => commands.GetValueOrDefault(module);

    internal string ExpandTarget(string text) => Expand(text.Replace("$(ERL_COMPILE_FLAGS)", "", StringComparison.Ordinal));

    internal string[] Flags => Get("ERL_COMPILE_FLAGS").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    internal string? GeneratorDirectory { get; private set; }

    internal string[] GeneratorFlags { get; private set; } = [];

    private string Expand(string text)
    {
        for (int depth = 0; depth <= variables.Count; depth++)
        {
            if (!Reference.IsMatch(text))
            {
                return text;
            }

            text = Reference.Replace(
                text,
                match =>
            {
                string key = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                if (key.StartsWith("origin ", StringComparison.Ordinal))
                {
                    return variables.ContainsKey(key[7..]) ? "file" : "undefined";
                }

                if (key.StartsWith("findstring ", StringComparison.Ordinal))
                {
                    var pair = key[11..].Split(',', 2);

                    return pair[1].Contains(pair[0], StringComparison.Ordinal) ? pair[0] : "";
                }

                if (key.StartsWith("shell cd ", StringComparison.Ordinal) && key.EndsWith(" && pwd", StringComparison.Ordinal))
                {
                    string path = key["shell cd ".Length..^" && pwd".Length];

                    var absolute = new Uri("file:///" + variables["CURDIR"].TrimStart('/') + "/" + path);

                    return absolute.LocalPath.Replace('\\', '/');
                }

                if (key.StartsWith("shell ", StringComparison.Ordinal))
                {
                    throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
                }

                return variables.GetValueOrDefault(key, "");
            }
            );
        }

        throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
    }

    private bool Condition(string line)
    {
        if (line.StartsWith("ifdef ", StringComparison.Ordinal) || line.StartsWith("ifndef ", StringComparison.Ordinal))
        {
            return (Get(line[(line.IndexOf(' ') + 1)..].Trim()).Length > 0) == line.StartsWith("ifdef ", StringComparison.Ordinal);
        }

        var operands = Expand(line[(line.IndexOf('(') + 1)..^1]).Split(',', 2);

        return (operands[0].Trim() == operands[1].Trim()) == line.StartsWith("ifeq", StringComparison.Ordinal);
    }

    private void Include(string name, string directory)
    {
        string path;
        if (name.EndsWith("/otp.mk", StringComparison.Ordinal))
        {
            path = "make/otp.mk.in";
        }
        else if (name.EndsWith("/epmd.mk", StringComparison.Ordinal))
        {
            path = "epmd";
        }
        else
        {
            var parts = directory.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach (string item in name.Split('/'))
            {
                if (item == "..")
                {
                    parts.RemoveAt(parts.Count - 1);
                }
                else if (item != ".")
                {
                    parts.Add(item);
                }
            }

            path = string.Join('/', parts);
            if (!Sources.Value.ContainsKey(path) && name.EndsWith("vsn.mk", StringComparison.Ordinal))
            {
                path = parts[1] + ".vsn";
            }
            else if (!Sources.Value.ContainsKey(path))
            {
                path += ".in";
            }
        }

        if (Sources.Value.TryGetValue(path, out string? source) && included.Add(path))
        {
            Parse(source, directory);
        }
    }

    private void Parse(string source, string directory)
    {
        string? target = null;
        bool active = true;
        var parents = new Stack<bool>();
        foreach (string raw in Regex.Replace(source.ReplaceLineEndings("\n"), @"\\\n[ \t]*", " ").Split('\n'))
        {
            string line = raw.Split('#', 2)[0].Trim();
            if (raw.StartsWith('\t'))
            {
                if (active && target is not null && line.Contains("$(ERL_COMPILE_FLAGS)", StringComparison.Ordinal))
                {
                    commands.Add(target, line);
                    target = null;
                }

                if (active && line.EndsWith(".asn1", StringComparison.Ordinal) && line.Contains("$(ERL_COMPILE_FLAGS)", StringComparison.Ordinal))
                {
                    string file = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[^1];
                    GeneratorDirectory = file.Contains('/') ? file[..file.LastIndexOf('/')] : ".";
                    GeneratorFlags = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                        .Where(token => token.StartsWith('+') || token.StartsWith("-b", StringComparison.Ordinal)).ToArray();
                }

                continue;
            }

            target = null;
            if (active && line.StartsWith("$(EBIN)/", StringComparison.Ordinal) && line.IndexOf(':') is int colon && colon > 0)
            {
                string file = Expand(line["$(EBIN)/".Length..colon]);
                if (file.EndsWith(".beam", StringComparison.Ordinal) && !file.Contains('%'))
                {
                    target = file[..^".beam".Length];
                }
            }
            else if (line.StartsWith("ifeq ", StringComparison.Ordinal) || line.StartsWith("ifneq ", StringComparison.Ordinal)
                || line.StartsWith("ifdef ", StringComparison.Ordinal) || line.StartsWith("ifndef ", StringComparison.Ordinal))
            {
                parents.Push(active);
                active = active && Condition(line);
            }
            else if (line == "else")
            {
                active = parents.Peek() && !active;
            }
            else if (line == "endif")
            {
                active = parents.Pop();
            }
            else if (active && line.StartsWith("include ", StringComparison.Ordinal))
            {
                Include(line[8..].Trim(), directory);
            }
            else if (active && Assignment.Match(line) is { Success: true } assignment)
            {
                string key = assignment.Groups[1].Value;
                string value = assignment.Groups[3].Value.Trim();
                if (value.StartsWith('@') && value.EndsWith('@') && value.Length > 2)
                {
                    string symbol = value[1..^1];
                    value = symbol == "SNMP_EMPTY_PDU_SIZE_DEFAULT"
                        ? Regex.Match(Read("lib/snmp/configure.ac"), @"\[with_snmp_empty_pdu_size=(\d+)\]").Groups[1].Value
                        : variables.GetValueOrDefault(symbol, "");
                }

                variables[key] = assignment.Groups[2].Value switch
                {
                    "+=" => variables.GetValueOrDefault(key, "") + " " + value,
                    "?=" => variables.GetValueOrDefault(key, value),
                    ":=" when key == "ERL_COMPILE_FLAGS" => Expand(value),
                    _ => value
                };
            }
        }

        if (parents.Count != 0)
        {
            throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
        }
    }
}
