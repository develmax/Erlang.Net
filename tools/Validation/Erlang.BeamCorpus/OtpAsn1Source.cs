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
        if (application != "eldap-1.3.1")
        {
            return null;
        }

        string input = Path.Combine(applicationDirectory, "asn1", module + ".asn1");
        if (!File.Exists(input))
        {
            return null;
        }

        var schema = new Asn1BerSchema(File.ReadAllText(input));
        if (schema.Name != module)
        {
            throw new InvalidOperationException(BeamCorpusDiagnostics.DifferentSchema(module, schema.Name));
        }

        string output = Path.Combine(report + ".sources", Guid.NewGuid().ToString("N"));
        Asn1BerErlangWriter.Write(schema, output, OtpWindowsReleaseProfiles.LdapAsn1Options);

        return (Path.Combine(output, schema.Name + ".erl"), OtpWindowsReleaseProfiles.LegacyBer(schema.Name));
    }
}
