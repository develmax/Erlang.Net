using Erlang;
using static CoreCheckNames;

internal sealed class CoreCheckInputs(ProcessContext context)
{
    internal readonly List<Term> Events = [];

    internal Term Argument(Term value)
    {
        if (value is not TupleTerm { Items: [Atom { Name: Callback }, Atom op, Integer arity] })
            return value;

        return new FunctionTerm((int)arity.Value, (_, args) => Invoke(op.Name, args));
    }

    internal static Term View(Term value) => value switch
    {
        FunctionTerm fun => Term.Tuple(Term.A(FunctionMarker), Term.I(fun.Arity)),
        TupleTerm tuple => new TupleTerm(tuple.Items.Select(View)),
        Cons cell => new Cons(View(cell.Head), View(cell.Tail)),
        _ => value
    };

    private ValueTask<Term> Call(string operation, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            Cerl,
            operation,
            arguments
        );

    private async ValueTask<Term> Invoke(string op, IReadOnlyList<Term> args)
    {
        Term node = args[0];
        Term state = args.Count == 2 ? args[1] : Nil.Value;
        Events.Add(Term.Tuple(Term.A(op), node, state));
        switch (op)
        {
            case Throw:
                throw new ErlangException(Term.A(Marker), ErlangExceptionClasses.Throw);
            case Abort when Events.Count == 2:
                throw new ErlangException(Term.A(Marker));
            case Abort or Identity:
                return args.Count == 1 ? node : state;
            case Rename:
                return await Call(IsVar, node) is Atom { Name: ErlangBooleanAtoms.True }
                    ? await Call(SetAnn, node, Term.List(Term.A(Renamed))) : node;
            case Replace:
                return await Call(IsInt, node) is Atom { Name: ErlangBooleanAtoms.True }
                    ? await Call(CVar, Term.I(4)) : node;
            case Count:
                return new Integer(((Integer)state).Value + 1);
            case Collect:
                return new Cons(node, state);
            case PreSkip when await Call(IsVar, node) is Atom { Name: ErlangBooleanAtoms.True }:
                return Term.A(Skip);
            case PreReplace when await Call(IsInt, node) is Atom { Name: ErlangBooleanAtoms.True }:
                node = await Call(CVar, Term.I(4));

                return Term.Tuple(node, new Integer(((Integer)state).Value + 10));
            case Pre or PreSkip or PreReplace:
                return Term.Tuple(node, new Integer(((Integer)state).Value + 10));
            case Post:
                return Term.Tuple(node, new Integer(((Integer)state).Value + 1));
            case BadResult:
                return Term.A(Bad);
            default:
                throw new InvalidDataException(UnsupportedCorpus);
        }
    }
}
