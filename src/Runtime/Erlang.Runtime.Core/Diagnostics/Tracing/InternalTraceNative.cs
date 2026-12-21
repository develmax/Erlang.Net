namespace Erlang;

internal static class InternalTraceNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (owner is null || module != InternalTraceNames.Module || !InternalTraceNames.Signatures.Contains((function, arity))) return false;
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != arity) throw new InvalidOperationException(InternalTraceNames.Foreign);
            owner.RequireBeamfileActor418(context);
            using var origin = TraceErrorOrigin.Enter(
                context,
                module,
                function,
                arguments
            );
            try
            {
                return ValueTask.FromResult(owner.ProcessTracing.InvokeTrace425(context, function, arguments));
            }
            catch (TraceValidation error)
            {
                throw Capture(
                    context,
                    function,
                    arguments,
                    new ErlangException(ErlangErrorReasons.BadArgument),
                    error.Cause
                );
            }
            catch (ErlangException error)
            {
                // Preserve an already captured exception unchanged. Core validation
                // now constructs this native origin before any stack exists.
                throw context.CaptureNativeFailure(
                    error,
                    module,
                    function,
                    arguments
                );
            }
        };

        return true;
    }

    private static ErlangException Capture(
        ProcessContext context,
        string function,
        IReadOnlyList<Term> arguments,
        ErlangException error,
        string? cause
    )
        => cause is null ? context.CaptureNativeFailure(
            error,
            InternalTraceNames.Module,
            function,
            arguments
        )
            : context.CaptureNativeFailureWithInfo(
                error,
                InternalTraceNames.Module,
                function,
                arguments,
                new MapTerm(new Dictionary<Term, Term>
                {
                    [Term.A(ProcessTraceNames.ErrorModule)] = Term.A(ProcessTraceNames.ErrorFormatter),
                    [Term.A(ProcessTraceNames.Cause)] = Term.A(cause)
                })
            );
}
