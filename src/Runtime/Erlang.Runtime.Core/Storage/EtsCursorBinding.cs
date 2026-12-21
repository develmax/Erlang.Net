namespace Erlang;

internal sealed class EtsCursorBinding
{
    private readonly ModuleRegistry registry;
    private readonly (string Function, int Arity) signature;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsCursorBinding(ProcessRuntime runtime, ModuleRegistry registry, (string Function, int Arity) signature)
    {
        Runtime = runtime;
        this.registry = registry;
        this.signature = signature;
        Body = Invoke;
    }

    private async ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry))
            throw new ArgumentException(EtsCursorNames.Foreign, nameof(context));
        if (arguments.Count != signature.Arity) throw new ArgumentException(EtsCursorNames.Invalid);
        Runtime.RequireMatchSpecActor419(context);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            var core = Runtime.EtsFoundation;

            return await core.CoreCursor420(context, signature.Function, arguments);

        }
        catch (RuntimeEtsCoreFailure failure)
        {
            string? cause = failure.Cause switch
            {
                RuntimeEtsCoreCause.Type => RuntimeEtsFacetNames.Type,
                RuntimeEtsCoreCause.Id => RuntimeEtsFacetNames.Id,
                RuntimeEtsCoreCause.Access => RuntimeEtsFacetNames.Access,
                _ => null
            };
            throw Failure(context, arguments, cause);
        }
        catch (ErlangException error)
        {
            if (error.AutomaticStackTraceCaptured || error.ExplicitStackTrace) throw;
            throw context.CaptureNativeFailureWithInfo(
                error,
                EtsCursorNames.Module,
                signature.Function,
                arguments,
                new MapTerm([new KeyValuePair<Term, Term>(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter))])
            );
        }
    }

    private ErlangException Failure(ProcessContext context, IReadOnlyList<Term> arguments, string? cause)
    {
        var entries = new List<KeyValuePair<Term, Term>> { new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter)) };
        if (cause is not null) entries.Add(new(Term.A(RuntimeEtsFacetNames.Cause), Term.A(cause)));

        return context.CaptureNativeFailureWithInfo(
            new ErlangException(ErlangErrorReasons.BadArgument),
            EtsCursorNames.Module,
            signature.Function,
            arguments,
            new MapTerm(entries)
        );
    }
}
