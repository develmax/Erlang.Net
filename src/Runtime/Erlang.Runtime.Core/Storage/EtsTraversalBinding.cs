namespace Erlang;

internal sealed class EtsTraversalBinding
{
    private readonly ModuleRegistry registry;
    private readonly (string Function, int Arity) signature;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsTraversalBinding(ProcessRuntime runtime, ModuleRegistry registry, (string Function, int Arity) signature)
    {
        Runtime = runtime;
        this.registry = registry;
        this.signature = signature;
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry)) throw new ArgumentException(EtsTraversalNames.Foreign);
        if (arguments.Count != signature.Arity) throw new ArgumentException(EtsTraversalNames.Signature);
        context.Cancellation.ThrowIfCancellationRequested();
        bool backward = signature.Function is EtsTraversalNames.Last or EtsTraversalNames.Previous or EtsTraversalNames.LastLookup or EtsTraversalNames.PreviousLookup;
        bool lookup = signature.Function is EtsTraversalNames.FirstLookup or EtsTraversalNames.LastLookup or EtsTraversalNames.NextLookup or EtsTraversalNames.PreviousLookup;
        try
        {
            return ValueTask.FromResult(Runtime.EtsFoundation.CoreTraverse416(
                context,
                arguments[0],
                signature.Arity == 2 ? arguments[1] : Nil.Value,
                signature.Arity == 2,
                backward,
                lookup
            ));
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
            var entries = new List<KeyValuePair<Term, Term>> { new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter)) };
            if (cause is not null) entries.Add(new(Term.A(RuntimeEtsFacetNames.Cause), Term.A(cause)));
            throw context.CaptureNativeFailureWithInfo(
                new ErlangException(ErlangErrorReasons.BadArgument),
                EtsTraversalNames.Module,
                signature.Function,
                arguments,
                new MapTerm(entries)
            );
        }
    }
}
