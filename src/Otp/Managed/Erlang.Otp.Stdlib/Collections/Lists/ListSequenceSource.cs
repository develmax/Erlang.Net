namespace Erlang;

internal static class ListSequenceSource
{
    internal const string File = "lists.erl";
    internal const int PublicClause = 478;
    internal const int BadArgument = 541;
    internal const int GroupWidth = 4;
    internal const int PairWidth = 2;
    internal const int WordsPerCell = 2;

    internal static Term Location(int arity)
    {
        Term file = Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File));
        Term line = Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(arity == 2 ? PublicClause : BadArgument));
        if (arity == 2)
            return Term.List(file, line);

        return Term.List(
            file,
            line,
            Term.Tuple(
                Term.A(RuntimeExceptionNames.ErrorInfo),
                new MapTerm(new Dictionary<Term, Term>
                {
                    [Term.A(RuntimeExceptionNames.Module)] = Term.A(RuntimeExceptionNames.Formatter(ListModuleNames.Module)!)
                })
            )
        );
    }
}
