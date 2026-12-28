namespace Erlang;

internal static class DirectOtpControl
{
    internal static Atom Boolean(bool value) => Term.A(value ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False);

    internal static bool Continue(ProcessContext context, CollectionFrame frame, Term left) => left switch
    {
        Atom { Name: ErlangBooleanAtoms.True } => true,
        Atom { Name: ErlangBooleanAtoms.False } => false,
        _ => throw frame.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadArgument), left))
    };

    internal static Term Raise(
        ProcessContext context,
        CollectionFrame frame,
        Term reason,
        bool throwing
    )
    {
        if (!throwing)
            throw frame.Error(context, reason);
        using var site = frame.Enter(context);

        throw context.CaptureSourceFailure(new ErlangException(reason, ErlangExceptionClasses.Throw));
    }

    internal static Term Caught(ErlangException error) => error.ExceptionClass switch
    {
        ErlangExceptionClasses.Throw => error.Reason,
        ErlangExceptionClasses.Exit => Term.Tuple(Term.A(ProcessMessageTags.LinkedExit), error.Reason),
        _ => Term.Tuple(Term.A(ProcessMessageTags.LinkedExit), Term.Tuple(error.Reason, error.StackTraceTerm))
    };

    internal static ValueTask<Term> Apply(
        ProcessContext context,
        Term module,
        Term function,
        Term[] values
    )
    {
        var call = ErlangApplyDispatch.Prepare(context, [module, function, Cons.From(values)]);

        return ErlangApplyDispatch.InvokeTarget(
            context,
            call.Module,
            call.Function,
            call.Arguments
        );
    }
}
