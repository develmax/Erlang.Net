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
        var module = ReadModuleFile(
            path,
            otpLibraryDirectory,
            includeDirectories,
            buildProfile
        );
        if (!string.Equals(Path.GetFileNameWithoutExtension(path), module.Name, StringComparison.Ordinal))
        {
            throw new NotSupportedException(BeamEmissionFormat.ModuleFileMismatch);
        }

        return ModuleCode(module, path);
    }

    internal static ModuleDefinition ReadModuleFile(
        string path,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        BeamReleaseBuildProfile? buildProfile = null
    )
    {
        var resolver = IncludeResolver(
            path,
            otpLibraryDirectory,
            includeDirectories,
            buildProfile
        );

        return Passes.BeamPassCompiler.ReadManagedModule(path, resolver, buildProfile) with { SourceFilePath = path };
    }
}
