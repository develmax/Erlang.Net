namespace Erlang;

internal sealed class MapKeysBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal MapKeysBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!MapKeysNative.TryCapture(
            runtime,
            MapKeysNames.Module,
            MapKeysNames.Function,
            MapKeysNames.Arity,
            out kernel!
        ))
            throw new InvalidOperationException(MapKeysNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
