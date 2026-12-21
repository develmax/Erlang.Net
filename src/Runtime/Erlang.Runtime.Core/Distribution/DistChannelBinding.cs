namespace Erlang;

internal sealed class DistChannelBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal DistChannelBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!DistChannelNative.TryCapture(
            runtime,
            DistChannelNames.Module,
            DistChannelNames.Function,
            DistChannelNames.Arity,
            out kernel!
        )) throw new InvalidOperationException(DistChannelNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
        => kernel(context, arguments);
}
