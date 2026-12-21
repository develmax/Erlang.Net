namespace Erlang;

internal sealed class EtsCompiledRunFailure(Term list, Term program, Term accumulator) : Exception
{
    internal IReadOnlyList<Term> ActualArguments { get; } = new Term[] { list, program, accumulator };
}
