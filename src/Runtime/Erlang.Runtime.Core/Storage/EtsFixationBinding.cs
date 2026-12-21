namespace Erlang;

internal sealed class EtsFixationBinding
{
    private readonly ModuleRegistry registry;
    private readonly (string Function, int Arity) signature;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsFixationBinding(ProcessRuntime runtime, ModuleRegistry registry, (string Function, int Arity) signature)
    {
        Runtime = runtime;
        this.registry = registry;
        this.signature = signature;
        Body = Invoke;
    }

    private async ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry))
            throw new ArgumentException(EtsFixationNames.Foreign, nameof(context));
        if (arguments.Count != signature.Arity) throw new ArgumentException(EtsFixationNames.Invalid);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            var core = Runtime.EtsFoundation;

            return signature.Function switch
            {
                EtsFixationNames.Fix => await core.CoreSafeFix420(context, arguments[0], arguments[1]),
                EtsFixationNames.Slot => core.CoreSlot420(context, arguments[0], arguments[1]),
                _ => throw new ArgumentException(EtsFixationNames.Invalid)
            };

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
        catch (EtsMutationFailure failure)
        {
            throw Failure(context, arguments, failure.Cause);
        }
    }

    private ErlangException Failure(ProcessContext context, IReadOnlyList<Term> arguments, string? cause)
    {
        var entries = new List<KeyValuePair<Term, Term>> { new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter)) };
        if (cause is not null) entries.Add(new(Term.A(RuntimeEtsFacetNames.Cause), Term.A(cause)));

        return context.CaptureNativeFailureWithInfo(
            new ErlangException(ErlangErrorReasons.BadArgument),
            EtsFixationNames.Module,
            signature.Function,
            arguments,
            new MapTerm(entries)
        );
    }
}
