using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamRelocatedDocumentationChecks
{
    internal const string TestName = "compiler/beam/relocated-filedoc-uses-the-mapped-source-directory";
    private const string Mismatch = "File documentation did not follow the logical source argument.";

    internal static Task Run()
    {
        var temp = Directory.CreateTempSubdirectory("beam-filedoc-relocation-");
        try
        {
            string source = temp.CreateSubdirectory("source").FullName;
            string installed = temp.CreateSubdirectory("installed").FullName;
            string include = temp.CreateSubdirectory("include").FullName;
            const string file = "renamed_document.erl";
            const string text = """
                -module(renamed_document).
                -moduledoc({file,"manual.md"}).
                -export([run/0]).
                run() -> ok.
                """;
            File.WriteAllText(Path.Combine(source, file), text);
            File.WriteAllText(Path.Combine(installed, file), text);
            File.WriteAllText(Path.Combine(installed, "manual.md"), "installed copy");
            File.WriteAllText(Path.Combine(include, "manual.md"), "unrelated include");
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                file,
                ".",
                [],
                []
            );
            var mapped = profile with
            {
                IncludePathMap = new BeamIncludePathMap(
                    file,
                    new BeamIncludeSearchDirectory(source, "."),
                    [new BeamIncludeSearchDirectory(include, "include")],
                    new Dictionary<string, BeamIncludeSearchDirectory>()
                )
            };

            byte[] Read(string path, BeamReleaseBuildProfile options) =>
                CodeGeneration.CompileBeamFile(Path.Combine(path, file), includeDirectories: [include], buildProfile: options);

            byte[] missing = Read(source, profile);
            if (!missing.AsSpan().SequenceEqual(Read(installed, mapped)))
            {
                throw new InvalidOperationException(Mismatch);
            }

            File.WriteAllText(Path.Combine(source, "manual.md"), "original documentation");
            byte[] original = Read(source, profile);
            if (original.AsSpan().SequenceEqual(missing) || !original.AsSpan().SequenceEqual(Read(installed, mapped)))
            {
                throw new InvalidOperationException(Mismatch);
            }
        }
        finally
        {
            temp.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }
}
