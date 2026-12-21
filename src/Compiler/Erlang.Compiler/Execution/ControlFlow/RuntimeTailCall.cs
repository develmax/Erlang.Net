namespace Erlang.Compiler;

internal sealed class RuntimeTailCall(
    string module,
    string function,
    Term[] arguments
) : Exception, IOwnedControlTransfer
{
    public string Module { get; } = module;
    public string Function { get; } = function;
    public Term[] Arguments { get; } = arguments;

    Exception IOwnedControlTransfer.TransferTerms506(Func<Term, Term> publish)
        => new RuntimeTailCall(Module, Function, SourceContinuationPayload.Arguments(Arguments, publish));
}
