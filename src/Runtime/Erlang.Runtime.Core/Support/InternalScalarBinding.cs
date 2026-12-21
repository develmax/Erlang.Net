namespace Erlang;

internal sealed class InternalScalarBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal InternalScalarBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!ErtsInternalScalarNative.TryCapture(
            runtime,
            ErtsInternalScalarNativeNames.Module,
            function,
            arity,
            out kernel!
        ))
            throw new InvalidOperationException(ErtsInternalScalarNativeNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
