namespace Erlang;

/// <summary>Source continuations retained across non-tail calls into guest code.</summary>
internal sealed class CollectionFrame(
    string module,
    string function,
    int arity,
    int line,
    string? sourceFile = null
)
{
    private const string File = "file";
    private const string Line = "line";
    private const string SourceExtension = ".erl";
    private readonly Term location = Term.List(
        Term.Tuple(Term.A(File), Term.String(sourceFile ?? module + SourceExtension)),
        Term.Tuple(Term.A(Line), Term.I(line))
    );

    internal IDisposable Enter(ProcessContext context)
        => context.EnterGeneratedFunction(
            module,
            function,
            arity,
            location,
            this
        );

    internal ErlangException Error(ProcessContext context, Term reason, IReadOnlyList<Term>? arguments = null)
    {
        var frame = new ErlangExecutionFrame(
            module,
            function,
            arity,
            context.CaptureExecutionChain(),
            SourceLocation: location
        );

        return RuntimeExceptionCapture.Source(
            context,
            new ErlangException(reason),
            frame,
            arguments
        );
    }

    internal ErlangException Clause(ProcessContext context, IReadOnlyList<Term> arguments)
        => Error(context, Term.A(ErlangErrorReasons.FunctionClause), arguments);

    internal ErlangException Case(ProcessContext context, Term result)
        => Error(context, Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), result));

    internal async ValueTask<Term> Invoke(ProcessContext context, Term function, IReadOnlyList<Term> arguments)
    {
        using var frame = Enter(context);
        try
        {
            if (function is FunctionTerm callback && callback.Arity == arguments.Count)
                return await context.InvokeLibraryCallback(callback, arguments);

            return await ListCallback.Invoke(context, function, arguments);
        }
        catch (ErlangException error)
        {
            throw context.CaptureSourceFailure(error);
        }
    }
}
