namespace Erlang;

internal sealed class DistSpawnBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal DistSpawnBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!DistSpawnNative.TryCapture(
            runtime,
            DistSpawnNames.Module,
            DistSpawnNames.Function,
            DistSpawnNames.Arity,
            out kernel!
        )) throw new InvalidOperationException(DistSpawnNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
        => kernel(context, arguments);
}
