namespace Erlang;

internal sealed class DistDecodeBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal DistDecodeBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!DistDecodeNative.TryCapture(
            runtime,
            DistDecodeNames.Module,
            DistDecodeNames.Function,
            DistDecodeNames.Arity,
            out kernel!
        ))
            throw new InvalidOperationException(DistDecodeNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
