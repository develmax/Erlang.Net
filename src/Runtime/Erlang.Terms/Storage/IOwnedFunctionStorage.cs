namespace Erlang;

internal interface IOwnedFunctionStorage : IOwnedTermSequence
{
    int ReadFunctionArity();

    IReadOnlyList<Term> ReadFunctionEnvironment();

    ValueTask<Term> InvokeFunctionBody(ITermExecutionContext context, IReadOnlyList<Term> arguments);
}
