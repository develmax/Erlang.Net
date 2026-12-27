namespace Erlang;

internal static class DirectOtpTraversal
{
    private const string Extension = ".erl";
    private const int GeneratorArity = 1;

    internal static ErlangException Exit(
        ProcessContext context,
        string module,
        string function,
        int arity,
        int line,
        Term reason
    )
    {
        var location = Term.List(
            Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(module + Extension)),
            Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
        );
        var frame = new ErlangExecutionFrame(
            module,
            function,
            arity,
            context.CaptureExecutionChain(),
            SourceLocation: location
        );

        return RuntimeExceptionCapture.Source(
            context,
            new ErlangException(reason, ErlangExceptionClasses.Exit),
            frame
        );
    }

    internal static async ValueTask<Term> Invoke(
        ProcessContext context,
        CollectionFrame frame,
        Term function,
        IReadOnlyList<Term> arguments
    )
    {
        // An invalid call_fun reports both the faulting instruction and
        // its continuation. A real callee contributes its own top frame.
        if (function is FunctionTerm callback && callback.Arity == arguments.Count)
            return await frame.Invoke(context, function, arguments);
        using var continuation = frame.Enter(context);
        Term reason = function is FunctionTerm
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadArity), Term.Tuple(function, Cons.From(arguments)))
            : Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function);

        throw frame.Error(context, reason);
    }

    internal static async ValueTask<Term> Collect(
        ProcessContext context,
        string module,
        string function,
        int line,
        Term input,
        ErlangFunction transform,
        int arity = GeneratorArity
    )
    {
        var values = new List<Term>();
        IDisposable? pending = null;

        CollectionFrame Frame() => new(
            module,
            function,
            arity,
            line
        );

        var transformSite = Frame();
        var tailSite = Frame();
        try
        {
            while (input is Cons cell)
            {
                using (transformSite.Enter(context))
                    values.Add(await transform(context, [cell.Head]));
                // The transform call and the recursive tail have different
                // return addresses. Consecutive pending tails share one address.
                pending ??= tailSite.Enter(context);
                input = cell.Tail;
            }
            if (input is not Nil)
                throw transformSite.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), input));

            return Cons.From(values);
        }
        finally
        {
            pending?.Dispose();
        }
    }
}
