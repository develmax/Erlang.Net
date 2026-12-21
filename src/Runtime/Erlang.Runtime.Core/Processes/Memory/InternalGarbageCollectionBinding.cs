namespace Erlang;

internal sealed class InternalGarbageCollectionBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal InternalGarbageCollectionBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!InternalGarbageCollectionNative.TryCapture(
            runtime,
            InternalGarbageCollectionNames.Module,
            InternalGarbageCollectionNames.Function,
            InternalGarbageCollectionNames.Arity,
            out kernel!
        )) throw new InvalidOperationException(InternalGarbageCollectionNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
        => kernel(context, arguments);
}
