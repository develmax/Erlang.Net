namespace Erlang.Compiler;

internal sealed record BeamModuleMetadata(
    IReadOnlyList<ModuleAttribute> Attributes,
    byte[]? Documentation,
    byte[]? CompileInfo = null,
    byte[]? DebugInfo = null,
    Term? AbstractForms = null,
    Term? TransformedDebugOptions = null,
    IReadOnlyDictionary<Term, Term>? ExecutableFileForms = null
);
