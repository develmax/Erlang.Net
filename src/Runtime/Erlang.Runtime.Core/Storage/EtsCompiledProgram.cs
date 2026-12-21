namespace Erlang;

// Public compile still constructs the complete existing AST representation.
// Native634 is an explicit internal diagnostic constructor, never a fallback.
internal sealed class EtsCompiledProgram
{
    internal EtsCompiledProgram(MatchSpecProgram program) => Executable = new(program);

    internal EtsCompiledProgram(MatchSavedProgram program) => Executable = new(program);

    internal EtsCompiledProgram(EtsCompiledExecutable executable) => Executable = executable;

    internal EtsCompiledExecutable Executable { get; }
}
