namespace Erlang;

internal sealed class EtsQueryBinding
{
    private readonly ModuleRegistry registry;
    private readonly string function;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsQueryBinding(ProcessRuntime runtime, ModuleRegistry registry, string function)
    {
        Runtime = runtime;
        this.registry = registry;
        this.function = function;
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry))
            throw new ArgumentException(EtsQueryNames.Foreign, nameof(context));
        if (arguments.Count != 2) throw new ArgumentException(EtsQueryNames.Signature);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            var core = Runtime.EtsFoundation;

            return ValueTask.FromResult(function switch
            {
                EtsQueryNames.MatchObject => core.CoreMatchObject414(context, arguments[0], arguments[1]),
                EtsQueryNames.Count => core.CoreSelectCount414(context, arguments[0], arguments[1]),
                EtsQueryNames.Reverse => core.CoreSelectReverse414(context, arguments[0], arguments[1]),
                _ => throw new InvalidOperationException(EtsQueryNames.Signature)
            });
        }
        catch (RuntimeEtsCoreFailure failure)
        {
            var entries = new List<KeyValuePair<Term, Term>> { new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter)) };
            string? cause = failure.Cause switch
            {
                RuntimeEtsCoreCause.Type => RuntimeEtsFacetNames.Type,
                RuntimeEtsCoreCause.Id => RuntimeEtsFacetNames.Id,
                RuntimeEtsCoreCause.Access => RuntimeEtsFacetNames.Access,
                _ => null
            };
            if (cause is not null) entries.Add(new(Term.A(RuntimeEtsFacetNames.Cause), Term.A(cause)));
            throw context.CaptureNativeFailureWithInfo(
                new ErlangException(ErlangErrorReasons.BadArgument),
                EtsQueryNames.Module,
                function,
                arguments,
                new MapTerm(entries)
            );
        }
    }
}
