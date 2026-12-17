namespace Erlang.Compiler;

public static partial class CodeGeneration
{
    /// <summary>Generate C# module definitions from Erlang source and its include inputs.</summary>
    public static string CompileModuleFile(
        string sourcePath,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        BeamReleaseBuildProfile? buildProfile = null
    )
    {
        string path = Path.GetFullPath(sourcePath);
        var preprocessor = OpenBeamSource(
            path,
            otpLibraryDirectory,
            includeDirectories,
            buildProfile
        );
        var tokens = preprocessor.Run();
        var parser = new Parser(preprocessor.CombinedSource, tokens, allowBeamOnLoad: false);
        var module = parser.ParseModule() with { SourceFilePath = path };
        if (!string.Equals(Path.GetFileNameWithoutExtension(path), module.Name, StringComparison.Ordinal))
        {
            throw new NotSupportedException(BeamEmissionFormat.ModuleFileMismatch);
        }

        return ModuleCode(module, path);
    }
}
