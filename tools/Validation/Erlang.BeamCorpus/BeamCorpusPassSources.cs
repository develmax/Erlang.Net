using Erlang.Compiler;

internal static class BeamCorpusPassSources
{
    internal static void Write(
        string manifest,
        string outputDirectory,
        string otpLibrary,
        string compilerVersion,
        IReadOnlyList<string> includes
    )
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(manifest))!;
        string[] paths = File.ReadLines(manifest)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Select(line => Path.GetFullPath(line, directory))
            .ToArray();
        if (paths.Length == 0 || paths.Any(path => !string.Equals(Path.GetExtension(path), ".erl", StringComparison.Ordinal))
            || paths.Select(Path.GetFileNameWithoutExtension).Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length)
        {
            throw new ArgumentException("List distinct Erlang source filenames in the pass source manifest.", nameof(manifest));
        }

        if (Directory.Exists(outputDirectory) && Directory.EnumerateFileSystemEntries(outputDirectory).Any())
        {
            throw new IOException("Use an empty output directory for generated compiler pass sources.");
        }

        var definitions = new Dictionary<string, Erlang.Term>
        {
            ["COMPILER_VSN"] = Erlang.Term.String(compilerVersion)
        };
        var generated = new List<(string Name, string Code)>(paths.Length);
        foreach (string path in paths)
        {
            var profile = new BeamReleaseBuildProfile(
                compilerVersion,
                path,
                Path.GetDirectoryName(path)!,
                [],
                [],
                PreprocessorDefinitions: definitions
            );
            string code = CodeGeneration.CompileModuleFile(
                path,
                otpLibrary,
                includes,
                profile
            );
            generated.Add((Path.ChangeExtension(Path.GetFileName(path), ".cs"), code));
        }

        Directory.CreateDirectory(outputDirectory);
        foreach (var (name, code) in generated)
        {
            File.WriteAllText(Path.Combine(outputDirectory, name), code);
        }
    }
}
