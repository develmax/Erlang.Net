namespace Erlang;

internal sealed class EtsReplaceBinding
{
    private readonly ModuleRegistry registry;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsReplaceBinding(ProcessRuntime runtime, ModuleRegistry registry)
    {
        Runtime = runtime;
        this.registry = registry;
        Body = Invoke;
    }

    private async ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry))
            throw new ArgumentException(EtsReplaceNames.Foreign, nameof(context));
        if (arguments.Count != EtsReplaceNames.Arity) throw new ArgumentException(EtsReplaceNames.Signature);
        Runtime.RequireMatchSpecActor419(context);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            return await Runtime.EtsFoundation.CoreReplace420(context, arguments[0], arguments[1]).ConfigureAwait(false);
        }
        catch (EtsMutationFailure failure)
        {
            throw context.CaptureNativeFailureWithInfo(
                new ErlangException(ErlangErrorReasons.BadArgument),
                EtsReplaceNames.Module,
                EtsReplaceNames.Function,
                arguments,
                new MapTerm([new KeyValuePair<Term, Term>(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter)), new KeyValuePair<Term, Term>(Term.A(RuntimeEtsFacetNames.Cause), Term.A(failure.Cause))])
            );
        }
        catch (ErlangException error)
        {
            if (error.AutomaticStackTraceCaptured || error.ExplicitStackTrace) throw;
            throw context.CaptureNativeFailureWithInfo(
                error,
                EtsReplaceNames.Module,
                EtsReplaceNames.Function,
                arguments,
                new MapTerm([new KeyValuePair<Term, Term>(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter))])
            );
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
            var entries = new List<KeyValuePair<Term, Term>>
            {
                new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter))
            };
            if (cause is not null) entries.Add(new(Term.A(RuntimeEtsFacetNames.Cause), Term.A(cause)));
            throw context.CaptureNativeFailureWithInfo(
                new ErlangException(ErlangErrorReasons.BadArgument),
                EtsReplaceNames.Module,
                EtsReplaceNames.Function,
                arguments,
                new MapTerm(entries)
            );
        }
    }
}
