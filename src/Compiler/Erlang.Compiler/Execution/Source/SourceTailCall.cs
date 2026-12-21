namespace Erlang.Compiler;

internal sealed class SourceTailCall(
    ModuleDefinition module,
    string function,
    IReadOnlyList<Term> arguments,
    ModuleCodeImage image
) : Exception, IOwnedControlTransfer
{
    public ModuleDefinition Module { get; } = module;
    public string Function { get; } = function;
    public IReadOnlyList<Term> Arguments { get; } = arguments;
    public ModuleCodeImage Image { get; } = image;

    Exception IOwnedControlTransfer.TransferTerms506(Func<Term, Term> publish)
        => new SourceTailCall(
            Module,
            Function,
            SourceContinuationPayload.Arguments(Arguments, publish),
            Image
        );
}
