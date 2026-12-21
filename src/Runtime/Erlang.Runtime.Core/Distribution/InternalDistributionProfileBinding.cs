namespace Erlang;

internal sealed class InternalDistributionProfileBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal InternalDistributionProfileBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!InternalDistributionProfileNative.TryCapture(
            runtime,
            InternalDistributionProfileNames.Module,
            InternalDistributionProfileNames.Function,
            InternalDistributionProfileNames.Arity,
            out kernel!
        )) throw new InvalidOperationException(InternalDistributionProfileNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
        => kernel(context, arguments);
}
