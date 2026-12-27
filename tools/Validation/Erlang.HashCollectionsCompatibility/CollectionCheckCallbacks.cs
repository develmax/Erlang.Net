using Erlang;
using static CollectionCheckNames;

internal static class CollectionCheckCallbacks
{
    internal static Term Expand(Term value, List<Term> events)
    {
        if (value is not TupleTerm { Items.Count: 3 } tuple || tuple.Items[0] is not Atom { Name: Event })
            return value;

        string operation = ((Atom)tuple.Items[2]).Name;

        return new FunctionTerm((int)((Integer)tuple.Items[1]).Value,
            (_, args) => ValueTask.FromResult(Invoke(operation, args, events)));
    }

    private static Term Invoke(string operation, IReadOnlyList<Term> args, List<Term> events)
    {
        Term key = args[0];
        events.Add(key);

        return operation switch
        {
            ArrayGenerate when ((Integer)key).Value.IsZero => Term.A(Done),
            ArrayGenerate => Term.Tuple(Term.Tuple(Term.A(Value), key), new Integer(((Integer)key).Value - 1)),
            ArrayMapFold => Term.Tuple(Term.Tuple(Term.A(Wrapped), key, args[1]), new Cons(Term.Tuple(key, args[1]), args[2])),
            ArrayLate when key.Equals(Term.I(LateKey)) => throw new ErlangException(Term.A(Marker), ErlangExceptionClasses.Throw),
            ArrayLate when args.Count == 1 => Term.Tuple(key, new Integer(((Integer)key).Value + 1)),
            ArrayLate => Term.Tuple(args[1], args[2]),
            Gather => new Cons(key, args[1]),
            CollectPairs => new Cons(Term.Tuple(key, args[1]), args[2]),
            TransformPair => Term.Tuple(Term.A(Wrapped), key, args[1]),
            MergePair => Term.Tuple(key, args[1], args[2]),
            RaiseLate when !key.Equals(Term.I(LateKey)) => args.Count == 1 ? Term.A(True) : args[1],
            RaiseLate => throw new ErlangException(Term.A(Marker), ErlangExceptionClasses.Throw),
            RaiseBadarg => throw new ErlangException(Term.A(ErlangErrorReasons.BadArgument), ErlangExceptionClasses.Throw),
            Wrap => Term.Tuple(Term.A(Wrapped), key),
            Constant => Term.A(Fixed),
            Keep => Term.A(True),
            Drop => Term.A(False),
            Even => Term.A(key is Integer number && number.Value.IsEven ? True : False),
            Remap when key is Integer item && item.Value % RemapDivisor == 0 =>
                Term.Tuple(Term.A(True), Term.Tuple(Term.A(New), key)),
            Remap => Term.A(key.Equals(Term.I(1)) ? False : True),
            Invalid => Term.A(Unexpected),
            Raise => throw new ErlangException(Term.A(Marker), ErlangExceptionClasses.Throw),
            _ => throw new InvalidDataException(UnknownCallback)
        };
    }
}
