using Erlang;
using Erlang.Compiler;

internal static class BeamCorpusPassSources
{
    private const string CompilerVersionMacro = "COMPILER_VSN";

    internal static void Write(
        string manifest,
        string outputDirectory,
        string otpLibrary,
        string compilerVersion,
        IReadOnlyList<string> includes
    )
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(manifest))!;
        var inputs = File.ReadLines(manifest)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => ReadSource(line, directory, compilerVersion))
            .ToArray();
        if (inputs.Length == 0
            || inputs.Select(input => Path.GetFileNameWithoutExtension(input.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Length)
        {
            throw new ArgumentException(BeamCorpusDiagnostics.InvalidPassSourceManifest, nameof(manifest));
        }

        if (Directory.Exists(outputDirectory) && Directory.EnumerateFileSystemEntries(outputDirectory).Any())
        {
            throw new IOException(BeamCorpusDiagnostics.NonEmptyPassDestination);
        }

        var generated = new List<(string Name, string Code)>(inputs.Length);
        foreach (var (path, definitions) in inputs)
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

    private static (string Path, Dictionary<string, Term> Definitions) ReadSource(
        string line,
        string directory,
        string compilerVersion
    )
    {
        string[] columns = line.Split('\t', StringSplitOptions.TrimEntries);
        if (!string.Equals(Path.GetExtension(columns[0]), ".erl", StringComparison.Ordinal))
        {
            throw new ArgumentException(BeamCorpusDiagnostics.InvalidPassSourceManifest);
        }

        var definitions = new Dictionary<string, Term>(StringComparer.Ordinal)
        {
            [CompilerVersionMacro] = Term.String(compilerVersion)
        };
        foreach (string macro in columns.Skip(1))
        {
            if (macro.Length == 0 || !(char.IsLetter(macro[0]) || macro[0] == '_')
                || macro.Any(value => !(char.IsLetterOrDigit(value) || value is '_' or '@'))
                || !definitions.TryAdd(macro, Term.A("true")))
            {
                throw new ArgumentException(BeamCorpusDiagnostics.InvalidPassSourceManifest);
            }
        }

        return (Path.GetFullPath(columns[0], directory), definitions);
    }
}
