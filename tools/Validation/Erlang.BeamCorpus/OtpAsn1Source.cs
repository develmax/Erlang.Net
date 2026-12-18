using Erlang;
using Erlang.Compiler;

internal static class OtpAsn1Source
{
    // The installed application keeps the schema but not the intermediate
    // ERLC output. Generate into the private report tree, never into src.
    internal static (string Source, BeamReleaseBuildProfile Profile)? Generate(
        string application,
        string applicationDirectory,
        string module,
        string report
    )
    {
        string input = Path.Combine(applicationDirectory, "asn1", module + ".asn1");
        if (!File.Exists(input))
        {
            return null;
        }

        var profile = OtpWindowsReleaseProfiles.LegacyBer(module, application);
        string output = Path.Combine(report + ".sources", Guid.NewGuid().ToString("N"));
        string directory = profile.WorkingDirectory + "/../asn1/";
        var inputs = Directory.EnumerateFiles(Path.GetDirectoryName(input)!, "*.asn*")
            .ToDictionary(path => directory + Path.GetFileName(path), File.ReadAllText);

        Write(
            directory + Path.GetFileName(input),
            inputs,
            output,
            OtpWindowsReleaseProfiles.BerOptions(profile.WorkingDirectory)
        );

        string source = Path.Combine(output, module + ".erl");
        // A different ASN.1 identifier also changes the generated -include.
        // Check the emitted declaration before EPP attempts to open that header.
        const string prefix = "-module(";
        string declaration = File.ReadLines(source).First(line => line.StartsWith(prefix, StringComparison.Ordinal));
        string declared = declaration[prefix.Length..^2].Trim().Trim((char)39);
        if (declared != module)
        {
            throw new InvalidOperationException(BeamCorpusDiagnostics.DifferentSchema(module, declared));
        }

        return (source, profile);
    }

    internal static void GenerateFiles(string schema, string output, IReadOnlyList<string> arguments)
    {
        string source = Path.GetFullPath(schema);
        string root = Path.GetDirectoryName(source)!;
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);
        var options = new List<Term>();
        var databases = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var times = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        int index = 0;
        if (arguments.Count > 0 && arguments[0] is "ber" or "per" or "uper" or "jer")
        {
            options.Add(Term.A(arguments[index++]));
        }
        else
        {
            options.Add(Term.A("ber"));
            options.Add(Term.A("legacy_erlang_types"));
        }

        while (index < arguments.Count && arguments[index] != "-I")
        {
            string option = arguments[index++];
            if (option is "der" or "maps" or "compact_bit_string" or "legacy_bit_string" or "legacy_erlang_types"
                or "undec_rest" or "no_ok_wrapper" or "warnings_as_errors" or "deterministic")
            {
                options.Add(Term.A(option));
            }
            else if (option is "n2n" or "macro_name_prefix" or "record_name_prefix" && index < arguments.Count)
            {
                string value = arguments[index++];
                options.Add(Term.Tuple(Term.A(option), option == "n2n" ? Term.A(value) : Term.String(value)));
            }
            else
            {
                throw new ArgumentException(BeamCorpusDiagnostics.GenerateAsn1Usage);
            }
        }

        options.Add(Term.A("noobj"));
        options.Add(Term.Tuple(Term.A("outdir"), Term.String(".")));
        AddDirectory(root, "");
        while (index < arguments.Count)
        {
            if (arguments[index++] != "-I" || index == arguments.Count)
            {
                throw new ArgumentException(BeamCorpusDiagnostics.GenerateAsn1Usage);
            }

            string directory = arguments[index++].Replace('\\', '/');
            options.Add(Term.Tuple(Term.A("i"), Term.String(directory)));
            AddDirectory(Path.GetFullPath(directory), directory.TrimEnd('/') + "/");
        }

        WriteFiles(output, Asn1Compiler.Generate(
            Path.GetFileName(source),
            inputs,
            options,
            databases,
            times
        ));

        void AddDirectory(string path, string prefix)
        {
            foreach (string file in Directory.EnumerateFiles(path, "*.asn*"))
            {
                string key = prefix + Path.GetFileName(file);
                string full = Path.GetFullPath(key);
                if (!times.TryAdd(full, File.GetLastWriteTime(file)))
                {
                    continue;
                }

                if (file.EndsWith(".asn1db", StringComparison.OrdinalIgnoreCase))
                {
                    databases.Add(full, File.ReadAllBytes(file));
                }
                else
                {
                    inputs.Add(full, File.ReadAllText(file));
                }
            }
        }
    }

    internal static void Write(
        string file,
        IReadOnlyDictionary<string, string> inputs,
        string output,
        IReadOnlyList<Term> options
    )
    {
        WriteFiles(output, Asn1Compiler.Generate(file, inputs, options));
    }

    private static void WriteFiles(string output, IReadOnlyDictionary<string, byte[]> generated)
    {
        Directory.CreateDirectory(output);
        foreach (var entry in generated)
        {
            File.WriteAllBytes(Path.Combine(output, entry.Key), entry.Value);
        }
    }
}
