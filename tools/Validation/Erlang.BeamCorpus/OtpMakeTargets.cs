using System.Globalization;
using System.Text.RegularExpressions;
using Erlang;
using Erlang.Compiler;

// Target-specific deltas to the Windows release's application-wide flags.
// Read the pinned make inputs as data. No shell or Makefile code is run.
internal sealed class OtpMakeTargets
{
    private static readonly Regex Removal = new(@"\$\(subst \+(\w+),,\$\(ERL_COMPILE_FLAGS\)\)");
    private readonly OtpBuildRules rules;

    internal OtpMakeTargets(string makefile)
        : this(new OtpBuildRules("include $(ERL_TOP)/make/$(TARGET)/otp.mk\n" + makefile))
    {
    }

    internal OtpMakeTargets(OtpBuildRules rules)
    {
        this.rules = rules;
    }

    internal static BeamReleaseBuildProfile? Resolve(
        string application,
        string module,
        BeamReleaseBuildProfile? profile
    )
    {
        string directory = "lib/" + application.Split('-')[0] + "/src";
        if (profile is null || !OtpBuildRules.Exists(directory))
        {
            return profile;
        }

        return new OtpMakeTargets(OtpBuildRules.Load(directory, false)).Apply(module, profile);
    }

    internal BeamReleaseBuildProfile Apply(string module, BeamReleaseBuildProfile profile)
    {
        if (rules.Command(module) is not string command)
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
        foreach (string token in rules.ExpandTarget(command).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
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
