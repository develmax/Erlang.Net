using Erlang.Compiler;

internal sealed class OtpWindowsPublicKeyIncludePaths(string library, DirectoryInfo generatedSource) : IDisposable
{
    internal static string Application => "public_key-" + OtpBuildRules.Version("public_key");
    private static string SourceDirectory => OtpBuildRules.BuildTop(false) + "/lib/public_key/src";
    private static string BootstrapKernel => OtpBuildRules.BuildTop(false) + "/bootstrap/lib/kernel";

    internal static OtpWindowsPublicKeyIncludePaths Create(string library, string generatedHeaders)
    {
        DirectoryInfo overlay = Directory.CreateTempSubdirectory("erlang-public-key-source-");
        try
        {
            // asn1/Makefile generates .hrl files in ../src, before the ordinary -I directories.
            foreach (string header in Directory.EnumerateFiles(generatedHeaders, "*.hrl"))
            {
                File.Copy(header, Path.Combine(overlay.FullName, Path.GetFileName(header)));
            }

            // The installer also copies generated public headers to
            // include/. Only headers with an ASN.1 input belong in src/.
            string application = Path.Combine(library, Application);
            string includes = Path.Combine(application, "include");
            if (Directory.Exists(includes))
            {
                foreach (string installedCopy in Directory.EnumerateFiles(includes, "*.hrl"))
                {
                    string file = Path.GetFileName(installedCopy);
                    string sourceCopy = Path.Combine(overlay.FullName, file);
                    if (!File.Exists(sourceCopy) && OtpWindowsReleaseProfiles.HasAsn1Input(
                        application,
                        Path.GetFileNameWithoutExtension(file)
                    ))
                    {
                        File.Copy(installedCopy, sourceCopy);
                    }
                }
            }

            return new(library, overlay);
        }
        catch
        {
            overlay.Delete(recursive: true);
            throw;
        }
    }

    internal BeamIncludePathMap? Find(
        string application,
        string source,
        BeamReleaseBuildProfile profile,
        string? sourceHeaders
    )
    {
        string sourceArgument = Path.GetFileName(source);
        // lib/public_key/asn1/Makefile writes the .erl and .hrl pair to
        // $(ESRC). The filename seen by epp is relative to the generator's
        // working directory, even when the host stages headers separately.
        if (application == Application
            && profile.RecordedSourceFile is { } input
            && input == "../src/" + sourceArgument
            && profile.WorkingDirectory == OtpBuildRules.BuildTop(false) + "/lib/public_key/asn1"
            && profile.SourcePath == profile.WorkingDirectory + "/" + input
            && profile.IncludeDirectories.Count == 0)
        {
            string work = sourceHeaders is null
                ? Path.Combine(library, Application, "asn1")
                : Path.Combine(
                    sourceHeaders,
                    "lib",
                    "public_key",
                    "asn1"
                );

            return new(
                input,
                new(work, "."),
                [],
                new Dictionary<string, BeamIncludeSearchDirectory>(StringComparer.Ordinal)
            )
            {
                PhysicalSourceDirectory = generatedSource.FullName
            };
        }

        string localInclude = SourceDirectory + "/../include";
        string asn1Include = SourceDirectory + "/../asn1";
        if (application != Application || profile.WorkingDirectory != SourceDirectory
            || profile.SourcePath != SourceDirectory + "/" + sourceArgument
            || !profile.IncludeDirectories.SequenceEqual([localInclude, asn1Include]))
        {
            return null;
        }

        string cwd = sourceHeaders is null
            ? Path.GetDirectoryName(source)!
            : Path.Combine(
                sourceHeaders,
                "lib",
                "public_key",
                "src"
            );
        string installedApplication = Path.Combine(library, Application);

        return new(
            sourceArgument,
            new(cwd, "."),
            [
                new(generatedSource.FullName, "."),
                new(Path.Combine(installedApplication, "include"), localInclude),
                new(Path.Combine(installedApplication, "asn1"), asn1Include)
            ],
            new Dictionary<string, BeamIncludeSearchDirectory>(StringComparer.Ordinal)
            {
                ["kernel"] = new(Path.Combine(library, "kernel-" + OtpBuildRules.Version("kernel")), BootstrapKernel)
            }
        );
    }

    public void Dispose() => generatedSource.Delete(recursive: true);
}
