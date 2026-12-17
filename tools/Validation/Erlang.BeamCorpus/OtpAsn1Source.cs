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

    internal static void Write(
        string file,
        IReadOnlyDictionary<string, string> inputs,
        string output,
        IReadOnlyList<Term> options
    )
    {
        var generated = Asn1Compiler.Generate(file, inputs, options);
        Directory.CreateDirectory(output);
        foreach (var entry in generated)
        {
            File.WriteAllBytes(Path.Combine(output, entry.Key), entry.Value);
        }
    }
}
