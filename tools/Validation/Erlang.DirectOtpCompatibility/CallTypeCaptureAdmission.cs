using Erlang;
using static CallTypeCheckNames;
using static DirectCheckNames;

// The malformed atom list carries fun erlang:is_boolean/1 in one failed
// lists:any_1/2 stack frame. Never turn it into an executable function.
internal static class CallTypeCaptureAdmission
{
    internal static Term Read(byte[] bytes)
    {
        RejectDefault(bytes);
        var callbacks = new List<FunctionTerm>();
        var decoded = ExternalTermFormat.DecodeOne(
            bytes,
            new EtfDecodeOptions
            {
                ExternalFunctionFactory = (identity, safe) =>
                {
                    var value = Inert(identity, safe);
                    callbacks.Add(value);

                    return value;
                }
            }
        );
        if (decoded.Used != bytes.Length)
            throw new InvalidDataException(Invalid);
        CheckFrame(decoded.Term, callbacks);
        CheckRejections(decoded.Term, callbacks);
        RejectDefault(bytes);

        return decoded.Term;
    }

    private static FunctionTerm Inert(ExternalFunctionIdentity identity, bool safe)
    {
        if (safe || identity is not { Module.Name: ErlangModule, Function.Name: Predicate, Arity: 1 })
            throw new InvalidDataException(Invalid);

        return new FunctionTerm(identity, (_, _) => throw new InvalidDataException(Invalid));
    }

    private static void CheckFrame(Term capture, List<FunctionTerm> callbacks)
    {
        if (callbacks is not [var expected])
            throw new InvalidDataException(Invalid);
        foreach (var module in Cons.Items(capture).Cast<TupleTerm>())
            foreach (var row in Cons.Items(module.Items[2]).Cast<TupleTerm>())
            {
                if (row.Items is not [Atom { Name: LinkedCheckNames.Direct }, Atom { Name: Module }, Atom { Name: Types }, Cons args, TupleTerm outcome]
                    || outcome.Items is not [Atom { Name: ExceptionTag }, Atom { Name: ErlangExceptionClasses.Error },
                        Atom { Name: ErlangErrorReasons.FunctionClause }, Cons { Head: TupleTerm frame }]
                    || frame.Items is not [Atom { Name: Lists }, Atom { Name: AnyLoop }, Cons supplied, _]
                    || Cons.Items(supplied).ToArray() is not [FunctionTerm predicate, Atom { Name: Broken }]
                    || !ReferenceEquals(predicate, expected))
                    continue;

                if (Cons.Items(args).ToArray() is not [Atom { Name: ErlangModule }, Atom { Name: Predicate }, Cons { Head: TupleTerm type, Tail: Nil }]
                    || type.Items is not [Atom { Name: AtomType }, Cons { Head: Atom { Name: FirstAtom }, Tail: Atom { Name: Broken } }])
                    throw new InvalidDataException(Invalid);

                return;
            }
        throw new InvalidDataException(Invalid);
    }

    private static void CheckRejections(Term capture, List<FunctionTerm> callbacks)
    {
        var allowed = new ExternalFunctionIdentity(Term.A(ErlangModule), Term.A(Predicate), 1);
        Reject(() => Inert(allowed, true));
        Reject(() => Inert(allowed with { Module = Term.A(Module) }, false));
        Reject(() => Inert(allowed with { Function = Term.A(Types) }, false));
        Reject(() => Inert(allowed with { Arity = 2 }, false));
        Reject(() => CheckFrame(capture, []));
        Reject(() => CheckFrame(capture, [.. callbacks, callbacks[0]]));
        Reject(() => CheckFrame(capture, [Inert(allowed, false)]));
    }

    private static void Reject(Action test)
    {
        try
        {
            test();
        }
        catch (InvalidDataException)
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    private static void RejectDefault(byte[] bytes)
    {
        try
        {
            ExternalTermFormat.Decode(bytes);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }
}
