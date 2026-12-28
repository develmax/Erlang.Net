namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    internal ValueTask<Term> CoreMatchObject414(ProcessContext context, Term identifier, Term pattern)
        => CoreSelect409(context, identifier, Term.List(Term.Tuple(
            pattern, Nil.Value, Term.List(Term.A(MatchSpecNames.Whole)))));

    internal ValueTask<Term> CoreSelectCount414(ProcessContext context, Term identifier, Term specification)
        => SelectRows(
            context,
            identifier,
            specification,
            reverse: false,
            countOnly: true
        );

    internal ValueTask<Term> CoreSelectReverse414(ProcessContext context, Term identifier, Term specification)
        => CoreSelect409(
            context,
            identifier,
            specification,
            reverse: true
        );
}
