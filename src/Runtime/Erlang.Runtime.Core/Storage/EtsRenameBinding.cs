namespace Erlang;

internal sealed class EtsRenameBinding
{
    private readonly ModuleRegistry registry;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal EtsRenameBinding(ProcessRuntime runtime, ModuleRegistry registry)
    {
        Runtime = runtime;
        this.registry = registry;
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (!ReferenceEquals(context.Runtime, Runtime) || !ReferenceEquals(context.Runtime.Modules, registry))
            throw new ArgumentException(EtsRenameNames.Foreign, nameof(context));
        if (arguments.Count != EtsRenameNames.Arity) throw new ArgumentException(EtsRenameNames.Signature);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            return ValueTask.FromResult(Runtime.EtsFoundation.CoreRename418(context, arguments[0], arguments[1]));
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
                EtsRenameNames.Module,
                EtsRenameNames.Rename,
                arguments,
                new MapTerm(entries)
            );
        }
    }
}
