namespace Erlang;

// Explicit errors and failed heads preserve the calling actor's source
// continuations and the source filename recorded in the release image.
internal static class DirectOtpFailure
{
    internal static ErlangException Clause(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        int line,
        string? sourceFile = null
    )
    {
        using var tail = context.EnterSourceTailCall(module, function);
        if (sourceFile is not null)
        {
            Term location = Term.List(
                Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(sourceFile)),
                Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
            );
            var located = new ErlangExecutionFrame(
                module,
                function,
                arguments.Count,
                context.CaptureExecutionChain(),
                SourceLocation: location
            );

            return RuntimeExceptionCapture.Source(
                context,
                new ErlangException(ErlangErrorReasons.FunctionClause),
                located,
                arguments
            );
        }
        if (line != 0)
            return new CollectionFrame(
                module,
                function,
                arguments.Count,
                line
            ).Clause(context, arguments);

        // OTP's generated behaviour_info/1 has no source location. Its
        // unmatched clause is attributed to the inlined function name.
        var frame = new ErlangExecutionFrame(
            module,
            DirectOtpTerms.BehaviourError,
            arguments.Count,
            context.CaptureExecutionChain(),
            SourceLocation: Nil.Value
        );

        return RuntimeExceptionCapture.Source(
            context,
            new ErlangException(ErlangErrorReasons.FunctionClause),
            frame,
            arguments
        );
    }

    internal static ErlangException BadArgument(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        int line
    )
    {
        using var tail = context.EnterSourceTailCall(module, function);
        var frame = new CollectionFrame(
            module,
            function,
            arguments.Count,
            line
        );

        return frame.Error(context, Term.A(ErlangErrorReasons.BadArgument), arguments);
    }
}
