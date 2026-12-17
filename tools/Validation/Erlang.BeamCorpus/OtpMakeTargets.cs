using System.Globalization;
using System.Text.RegularExpressions;
using Erlang;
using Erlang.Compiler;

// Target-specific deltas to the Windows release's application-wide flags.
// Read the pinned make inputs as data. No shell or Makefile code is run.
internal sealed class OtpMakeTargets
{
    private static readonly Regex Variable = new(@"\$\((\w+)\)");
    private static readonly Regex Assignment = new(@"^(\w+)\s*=\s*(.*)$");
    private static readonly Regex Removal = new(@"\$\(subst \+(\w+),,\$\(ERL_COMPILE_FLAGS\)\)");
    private static readonly Lazy<Dictionary<string, OtpMakeTargets>> Recipes = new(Load);
    private readonly Dictionary<string, string> rules = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal)
    {
        ["EMULATOR"] = "beam"
    };

    private static Dictionary<string, OtpMakeTargets> Load()
    {
        var assembly = typeof(OtpMakeTargets).Assembly;
        const string prefix = "OtpReleaseInputs.recipes.";

        string Read(string name)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(prefix + name + ".mk")!);

            return reader.ReadToEnd();
        }

        var result = new Dictionary<string, OtpMakeTargets>(StringComparer.Ordinal);
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (resource.StartsWith(prefix, StringComparison.Ordinal) && resource.EndsWith(".vsn.mk", StringComparison.Ordinal))
            {
                string app = resource[prefix.Length..^".vsn.mk".Length];
                result.Add(app, new OtpMakeTargets(Read("epmd") + "\n" + Read(app + ".vsn") + "\n" + Read(app)));
            }
        }

        return result;
    }

    internal OtpMakeTargets(string makefile)
    {
        string? target = null;
        foreach (string line in Regex.Replace(makefile.ReplaceLineEndings("\n"), @"\\\n\s*", " ").Split('\n'))
        {
            if (line.StartsWith('\t'))
            {
                if (target is not null)
                {
                    rules.Add(target, line.Trim());
                    target = null;
                }

                continue;
            }

            target = null;
            if (line.StartsWith("$(EBIN)/", StringComparison.Ordinal) && line.IndexOf(':') is int colon && colon > 0)
            {
                string file = Expand(line["$(EBIN)/".Length..colon]);
                if (file.EndsWith(".beam", StringComparison.Ordinal))
                {
                    target = file[..^".beam".Length];
                }
            }
            else if (Assignment.Match(line) is { Success: true } assignment)
            {
                values[assignment.Groups[1].Value] = assignment.Groups[2].Value.Trim();
            }
        }
    }

    private string Expand(string text)
    {
        for (int depth = 0; depth <= values.Count; depth++)
        {
            string expanded = Variable.Replace(text, m => values.GetValueOrDefault(m.Groups[1].Value, m.Value));
            if (expanded == text)
            {
                return expanded;
            }

            text = expanded;
        }

        throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
    }

    internal static BeamReleaseBuildProfile? Resolve(
        string application,
        string module,
        BeamReleaseBuildProfile? profile
    )
    {
        if (profile is null || !Recipes.Value.TryGetValue(application.Split('-')[0], out var targets))
        {
            return profile;
        }

        return targets.Apply(module, profile);
    }

    internal BeamReleaseBuildProfile Apply(string module, BeamReleaseBuildProfile profile)
    {
        if (!rules.TryGetValue(module, out string? command))
        {
            return profile;
        }

        var flags = profile.WarningOptions.ToList();
        var includes = profile.IncludeDirectories.ToList();
        var definitions = new List<KeyValuePair<string, Term>>();
        command = Removal.Replace(command, match =>
        {
            flags.RemoveAll(flag => flag == match.Groups[1].Value);

            return string.Empty;
        });
        foreach (string token in Expand(command).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("-I", StringComparison.Ordinal))
            {
                includes.Add(profile.WorkingDirectory + "/" + token[2..]);
            }
            else if (token.StartsWith("-D", StringComparison.Ordinal))
            {
                string[] parts = token[2..].Split('=', 2);
                if (parts.Length != 2 || parts[1].Contains("$(", StringComparison.Ordinal))
                {
                    throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
                }

                string value = parts[1].Trim('\'', '"', '\\');
                definitions.Add(new(parts[0], int.TryParse(parts[1], CultureInfo.InvariantCulture, out int number)
                    ? Term.I(number) : Term.String(value)));
            }
        }

        profile = profile with { IncludeDirectories = includes, WarningOptions = flags };
        if (definitions.Count == 0)
        {
            return profile;
        }

        // erl_compile:parse_generic_option/3 prepends every -D to Defs.
        definitions.Reverse();
        var ordered = definitions.ToDictionary(StringComparer.Ordinal);

        return profile with { RecordedDefinitions = ordered, PreprocessorDefinitions = ordered };
    }
}
