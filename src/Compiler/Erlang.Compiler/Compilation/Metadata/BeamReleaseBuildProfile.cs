namespace Erlang.Compiler;

public sealed record BeamReleaseBuildProfile(
    string CompilerVersion,
    string SourcePath,
    string WorkingDirectory,
    IReadOnlyList<string> IncludeDirectories,
    IReadOnlyList<string> WarningOptions,
    string? InsertedVersion = null,
    string InsertedAttributeName = "vsn",
    int? WarningsBeforeInsertion = null,
    IReadOnlyDictionary<string, Term>? RecordedDefinitions = null,
    IReadOnlyList<Term>? RecordedCompileOptions = null,
    bool EmitAbstractCode = true,
    bool RecordSourceFileInLineTable = false,
    IReadOnlyList<Term>? RecordedDebugOptions = null,
    string? RecordedSourceFile = null,
    IReadOnlyDictionary<string, string>? RecordedIncludeFiles = null,
    IReadOnlyDictionary<string, Term>? PreprocessorDefinitions = null,
    bool EmitDocumentation = true
)
{
    /// <summary>Select the translated compile backend (noenv_forms/2) for nested transform compilation.</summary>
    public bool UseManagedCompilerForTransforms { get; init; }

    public BeamIncludePathMap? IncludePathMap { get; init; }

    /// <summary>Include names assigned by the build to executable source locations.</summary>
    public IReadOnlyDictionary<string, string>? RecordedExecutableIncludePaths { get; init; }

    public IReadOnlyDictionary<string, string>? RecordedIncludeLibraryRoots { get; init; }

    /// <summary>Logical build paths keyed by the index of the supplied physical include directory.</summary>
    public IReadOnlyDictionary<int, string>? RecordedIncludeSearchDirectories { get; init; }
}
