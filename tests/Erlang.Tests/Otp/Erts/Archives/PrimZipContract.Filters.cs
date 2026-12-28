using static Erlang.Tests.PrimZipContractNames;

namespace Erlang.Tests;

internal sealed partial class PrimZipContract
{
    private FunctionTerm Filter(string mode)
        => new(
            2,
            async (execution, args) =>
        {
            Require(ReferenceEquals(execution, context));
            var file = ((TupleTerm)args[0]).Items;
            var name = file[0];
            Term entry = Term.Tuple(name, await Observe(() => Apply(file[1])), await Observe(() => Apply(file[2])));
            Term next = new Cons(entry, args[1]);
            Term yes = Bool(true), no = Bool(false);

            Term Decision(Term rule) => Term.Tuple(yes, rule, next);
            var cause = Term.Tuple(Term.A(Example), name);

            return mode switch
            {
                Keep => Decision(yes),
                Drop => Decision(no),
                Rename => Decision(Term.Tuple(yes, Term.Tuple(Term.A(Renamed), name))),
                Expand => Decision(Term.List(
                    yes,
                    Term.List(no, Term.Tuple(yes, Term.Tuple(Term.A(Copy), name))),
                    Nil.Value,
                    Term.Tuple(
                        yes,
                        Term.A(Also),
                        file[1],
                        file[2]
                    )
                )),
                Replace => Decision(Term.Tuple(
                    yes,
                    name,
                    Term.A(BadInfo),
                    Term.A(BadBin)
                )),
                Stop => Term.Tuple(no, yes, next),
                LateStop => Term.Tuple(Bool(args[1] is Nil), no, next),
                InvalidContinue => Term.Tuple(Term.A(Bad), yes, next),
                InvalidInclude => Decision(Term.A(Invalid)),
                InvalidResult => Term.A(Invalid),
                InvalidList => Decision(Term.List(yes, Term.A(Invalid))),
                Improper => Decision(new Cons(yes, Term.A(Bad))),
                Raise => throw new ErlangException(Example),
                Exit => throw new ErlangException(Term.A(Example), ErlangExceptionClasses.Exit),
                Throw => throw new ErlangException(cause, ErlangExceptionClasses.Throw),
                ThrowMarker => throw new ErlangException(Term.Tuple(Term.A(Marker), cause), ErlangExceptionClasses.Throw),
                _ => throw new InvalidDataException(mode)
            };
        }
        );
}
