using Erlang.Compiler;
using Erlang;

internal static class OtpWindowsReleaseProfiles
{
    internal static BeamReleaseBuildProfile? FindForSource(
        string application,
        string relativeSource,
        string? physicalSource = null
    )
    {
        string[] parts = relativeSource.Replace('\\', '/').Split('/');
        int dash = application.LastIndexOf('-');
        if (parts.Length < 4 || parts[0] != "lib" || parts[1] != application || dash <= 0
            || parts.Any(part => part is "" or "." or ".."))
        {
            return null;
        }

        string app = application[..dash];
        if (OtpBuildRules.Version(app) != application[(dash + 1)..])
        {
            return null;
        }

        string module = Path.GetFileNameWithoutExtension(relativeSource);
        string source = module + ".erl";
        string dir = string.Join('/', parts[2..^1]);
        if (dir.StartsWith("doc/examples/", StringComparison.Ordinal))
        {
            dir = dir["doc/".Length..];
        }

        string parent = "lib/" + app + "/";
        if (app == "erts" && dir == "src")
        {
            parent = "erts/preloaded/";
            if (physicalSource is not null && File.Exists(Path.ChangeExtension(physicalSource, ".S")))
            {
                source = module + ".S";
            }
        }

        if (dir == "src" && physicalSource is not null && OtpBuildRules.Exists(parent + "asn1")
            && HasAsn1Input(Path.GetDirectoryName(Path.GetDirectoryName(physicalSource)!)!, module))
        {
            return GeneratedSource(parent + "asn1", source);
        }

        string? working = OtpBuildRules.InstalledDirectory(parent + dir);
        if (working is null && dir.StartsWith("src/", StringComparison.Ordinal) && OtpBuildRules.Exists(parent + "src")
            && OtpBuildRules.Load(parent + "src", false).Get("VPATH").Split(':').Contains(dir["src/".Length..]))
        {
            working = parent + "src";
        }

        if (working is not null && (parent + dir).StartsWith(working + "/", StringComparison.Ordinal))
        {
            source = (parent + dir)[(working.Length + 1)..] + "/" + source;
        }

        if (working is null)
        {
            return null;
        }

        bool local = source.EndsWith(".S", StringComparison.Ordinal)
            || OtpWindowsPrebuild.RequiresBuild(app, "ebin/" + module + ".beam");
        var profile = Build(working, source, local);

        return dir == "src" ? OtpMakeTargets.Resolve(application, module, profile) : profile;
    }

    internal static string Root(BeamReleaseBuildProfile profile) =>
        OtpBuildRules.BuildTop(profile.WorkingDirectory.StartsWith(OtpBuildRules.BuildTop(true) + "/", StringComparison.Ordinal)) + "/";

    private static BeamReleaseBuildProfile Build(string relative, string source, bool local)
    {
        string directory = OtpBuildRules.BuildTop(local) + "/" + relative;

        return Profile(
            OtpBuildRules.Load(relative, local),
            OtpBuildRules.Compiler(local),
            directory,
            source
        );
    }

    internal static BeamReleaseBuildProfile Profile(
        OtpBuildRules rules,
        string compiler,
        string directory,
        string source
    )
    {
        var includes = new List<string>();
        var warnings = new List<string>();
        var defines = new List<(string Name, Term? Value)>();
        string? version = null;
        string attribute = "vsn";
        int? insertion = null;
        int debug = -1;
        bool transform = false;
        string[] flags = rules.Flags;
        for (int i = 0; i < flags.Length; i++)
        {
            string flag = flags[i];
            if (flag.StartsWith("-I", StringComparison.Ordinal))
            {
                string path = (flag.Length == 2 ? flags[++i] : flag[2..]).TrimEnd('/');
                includes.Add(path.StartsWith('/') || Path.IsPathRooted(path) ? path : directory + "/" + path);
            }
            else if (flag.StartsWith("-D", StringComparison.Ordinal))
            {
                string[] pair = flag[2..].Trim('\'').Split('=', 2);
                Term? value = null;
                if (pair.Length == 2)
                {
                    string token = pair[1].Replace("\\\"", "\"", StringComparison.Ordinal);
                    value = token.StartsWith('"') ? Term.String(token.Trim('"'))
                        : int.TryParse(token, System.Globalization.CultureInfo.InvariantCulture, out int number) ? Term.I(number)
                        : Term.A(token);
                }

                defines.Add((pair[0], value));
            }
            else if (flag.StartsWith('+'))
            {
                string option = flag[1..].Trim('\'');
                if (option == "debug_info")
                {
                    debug = warnings.Count;
                }
                else if (option == "{parse_transform,sys_pre_attributes}")
                {
                    transform = true;
                }
                else if (option.StartsWith("{attribute,insert,", StringComparison.Ordinal) && transform)
                {
                    string[] fields = option[1..^1].Split(',', 4);
                    attribute = fields[2];
                    version = fields[3].Trim('"');
                    insertion = warnings.Count;
                }
                else if (option.StartsWith('{'))
                {
                    throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
                }
                else
                {
                    warnings.Add(option);
                }
            }
        }

        if (debug < 0 || transform != (version is not null))
        {
            throw new InvalidDataException(BeamCorpusDiagnostics.InvalidRecipe);
        }

        defines.Reverse();
        var definitions = defines.Count == 0 ? null : defines.ToDictionary(item => item.Name, item => item.Value ?? Term.A("true"));
        bool bare = defines.Any(item => item.Value is null);
        int before = insertion ?? warnings.Count;
        var profile = new BeamReleaseBuildProfile(
            compiler,
            directory + "/" + source,
            directory,
            includes,
            warnings,
            version,
            attribute,
            bare || before == warnings.Count ? null : before,
            RecordedDefinitions: bare ? null : definitions,
            PreprocessorDefinitions: definitions,
            EmitDocumentation: !warnings.Contains("no_docs"),
            RecordedSourceFile: source.Contains('/') ? source : null
        );

        if (!bare && debug == 0)
        {
            return profile;
        }

        // erl_compile prepends -D, preserves -I order and passes + options
        // in command order. Dbgi retains only the valueless definitions.
        var declared = defines.Select(item => item.Value is null
            ? Term.Tuple(Term.A("d"), Term.A(item.Name))
            : Term.Tuple(Term.A("d"), Term.A(item.Name), item.Value)).ToArray();
        var search = includes.Select(path => Term.Tuple(Term.A("i"), Term.String(path))).ToArray();
        var debugOptions = new List<Term>(declared.Where(item => item.Items.Count == 2));
        debugOptions.Add(Term.Tuple(Term.A("cwd"), Term.String(directory)));
        debugOptions.AddRange(search);
        var compile = new List<Term> { Term.A("debug_info") };
        compile.AddRange(declared);
        compile.AddRange(search);
        for (int index = 0; index <= warnings.Count; index++)
        {
            if (index == debug)
            {
                debugOptions.Add(Term.A("debug_info"));
            }

            if (index == insertion && version is not null)
            {
                var insert = Term.Tuple(
                    Term.A("attribute"),
                    Term.A("insert"),
                    Term.A(attribute),
                    Term.String(version)
                );
                compile.Add(Term.Tuple(Term.A("parse_transform"), Term.A("sys_pre_attributes")));
                compile.Add(insert);
                debugOptions.Add(insert);
            }

            if (index < warnings.Count)
            {
                compile.Add(Term.A(warnings[index]));
                debugOptions.Add(Term.A(warnings[index]));
            }
        }

        return profile with { RecordedDebugOptions = debugOptions, RecordedCompileOptions = bare ? compile : null };
    }

    internal static BeamReleaseBuildProfile BindIncludes(
        string library,
        string application,
        string source,
        BeamReleaseBuildProfile profile,
        string? sourceHeaders = null,
        OtpWindowsPublicKeyIncludePaths? publicKeyIncludePaths = null
    )
    {
        var includePaths = publicKeyIncludePaths?.Find(
            application,
            source,
            profile,
            sourceHeaders
        ) ?? OtpWindowsReleaseIncludePaths.Find(
            library,
            application,
            source,
            profile,
            sourceHeaders
        );

        return profile with { IncludePathMap = includePaths };
    }

    // lib/public_key/asn1/Makefile has equivalent .asn1 and .set.asn
    // pattern rules. The release installer drops the latter descriptors.
    internal static bool HasAsn1Input(string applicationRoot, string module)
    {
        string inputs = Path.Combine(applicationRoot, "asn1");

        return File.Exists(Path.Combine(inputs, module + ".asn1"))
            || File.Exists(Path.Combine(inputs, module + ".set.asn"))
            || typeof(OtpWindowsReleaseProfiles).Assembly.GetManifestResourceInfo(
                "OtpReleaseInputs.public_key." + module + ".set.asn"
            ) is not null;
    }

    internal static BeamReleaseBuildProfile PublicKeyAsn1(string module) =>
        GeneratedSource("lib/public_key/asn1", module + ".erl");

    private static BeamReleaseBuildProfile GeneratedSource(string directory, string source)
    {
        string destination = OtpBuildRules.Load(directory, false).Get("ESRC");

        return Build(directory, destination + "/" + source, false);
    }

    internal static BeamReleaseBuildProfile LegacyBer(string module, string application)
    {
        string app = application.Split('-')[0];
        string source = OtpBuildRules.BuildTop(false) + "/lib/" + app + "/src";
        var rules = OtpBuildRules.Load("lib/" + app + "/src", false);
        var profile = Profile(
            rules,
            OtpBuildRules.Compiler(false),
            source,
            module + ".erl"
        );
        string output = source + "/" + rules.Get("EBIN");
        var options = BerOptions(source);
        var compile = options.Where(term => term is not Atom { Name: "ber" or "warnings_as_errors" }
            && term is not TupleTerm { Items: [Atom { Name: "outdir" }, _] }).ToList();
        string[] extra = [".", source + "/" + rules.GeneratorDirectory];
        compile.AddRange(extra.Select(path => Term.Tuple(Term.A("i"), Term.String(path))));

        return profile with
        {
            SourcePath = output + "/" + module + ".erl",
            IncludeDirectories = [.. profile.IncludeDirectories, .. extra],
            WarningOptions = rules.Flags.Where(flag => flag.StartsWith("+warn_", StringComparison.Ordinal)).Select(flag => flag[1..]).ToArray(),
            RecordedCompileOptions = [Term.A("debug_info"), .. compile.Where(term => term is not Atom { Name: "debug_info" }
                && term is not TupleTerm { Items: [Atom { Name: "cwd" }, _] })],
            RecordSourceFileInLineTable = true,
            RecordedDebugOptions = compile
        };
    }

    internal static Term[] BerOptions(string source)
    {
        string relative = source[(OtpBuildRules.BuildTop(false).Length + 1)..];
        var rules = OtpBuildRules.Load(relative, false);
        string mode = rules.GeneratorFlags.Single(flag => flag.StartsWith("-b", StringComparison.Ordinal))[2..];
        var flags = rules.Flags;
        var options = new List<Term>
        {
            Term.A("warnings"),
            Term.A(mode),
            Term.A("errors"),
            Term.Tuple(Term.A("cwd"), Term.String(source)),
            Term.Tuple(Term.A("outdir"), Term.String(source + "/" + rules.Get("EBIN")))
        };
        options.AddRange(flags.Where(flag => flag.StartsWith("-I", StringComparison.Ordinal))
            .Select(flag => Term.Tuple(Term.A("i"), Term.String(source + "/" + flag[2..]))));
        options.AddRange(flags.Where(flag => flag == "-Werror").Select(_ => Term.A("warnings_as_errors")));
        options.AddRange(rules.GeneratorFlags.Concat(flags).Where(flag => flag.StartsWith('+')).Select(flag => Term.A(flag[1..])));

        return options.ToArray();
    }
}
