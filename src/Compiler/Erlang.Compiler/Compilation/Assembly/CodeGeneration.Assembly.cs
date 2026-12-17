namespace Erlang.Compiler;

public static partial class CodeGeneration
{
    /// <summary>Assemble BEAM instructions and optionally attach abstract forms from a companion source file.</summary>
    public static byte[] CompileBeamAssemblyFile(
        string assemblyPath,
        BeamReleaseBuildProfile buildProfile,
        string? abstractSourcePath = null,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null
    )
    {
        string? companion = abstractSourcePath is null ? null : Path.GetFullPath(abstractSourcePath);

        return Passes.BeamPassCompiler.CompileAssembly(
            Path.GetFullPath(assemblyPath),
            buildProfile,
            companion,
            companion is null ? null : IncludeResolver(
                companion,
                otpLibraryDirectory,
                includeDirectories,
                buildProfile
            )
        );
    }
}
