namespace Erlang;

internal static class RuntimeSystemFlag
{
    internal static bool TrySet(Term selector, out Term result)
    {
        // The release OTP bif.c branch deliberately ignores the second argument.
        if (selector is Atom { Name: RuntimeSystemFlagNames.DebugFlags })
        {
            result = Term.A(ErlangBooleanAtoms.True);

            return true;
        }

        result = Nil.Value;

        return false;
    }

    internal static ErlangException Invalid(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        // OTP adds badopt only when none of the selector branches matched.
        var info = new MapTerm([
            new(Term.A(ProcessTraceNames.ErrorModule), Term.A(ProcessTraceNames.ErrorFormatter)),
            new(Term.A(ProcessTraceNames.Cause), Term.A(ProcessTraceNames.BadOption))
        ]);

        return new ErlangException(ErlangErrorReasons.BadArgument)
        {
            ExplicitStackTrace = true,
            StackTraceTerm = context.CaptureErrorStack(Cons.From(arguments), info, SequenceTraceNames.SystemFlag)
        };
    }
}
