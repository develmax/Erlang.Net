namespace Erlang;

internal sealed class EtsMutationBinding
{
    private readonly ModuleRegistry registry;
    private readonly (string Function, int Arity) signature;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsMutationBinding(ProcessRuntime runtime, ModuleRegistry registry, (string Function, int Arity) signature)
    {
        Runtime = runtime;
        this.registry = registry;
        this.signature = signature;
        Body = Invoke;
    }

    private async ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry))
            throw new ArgumentException(EtsMutationNames.Foreign, nameof(context));
        if (arguments.Count != signature.Arity) throw new ArgumentException(EtsMutationNames.Signature);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            var core = Runtime.EtsFoundation;

            return signature switch
            {
                (EtsMutationNames.InsertNew, 2) => await core.CoreInsertNew414(context, arguments[0], arguments[1]).ConfigureAwait(false),
                (EtsMutationNames.Take, 2) => await core.CoreRemove414(
                    context,
                    arguments[0],
                    arguments[1],
                    take: true
                ).ConfigureAwait(false),
                (EtsMutationNames.DeleteObject, 2) => await core.CoreRemove414(
                    context,
                    arguments[0],
                    arguments[1],
                    take: false
                ).ConfigureAwait(false),
                (EtsMutationNames.Update, 3) => await core.CoreUpdateElement414(
                    context,
                    arguments[0],
                    arguments[1],
                    arguments[2],
                    false,
                    Nil.Value
                ).ConfigureAwait(false),
                (EtsMutationNames.Update, 4) => await core.CoreUpdateElement414(
                    context,
                    arguments[0],
                    arguments[1],
                    arguments[2],
                    true,
                    arguments[3]
                ).ConfigureAwait(false),
                _ => throw new InvalidOperationException(EtsMutationNames.Signature)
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
            EtsMutationNames.Module,
            signature.Function,
            arguments,
            new MapTerm(entries)
        );
    }
}
