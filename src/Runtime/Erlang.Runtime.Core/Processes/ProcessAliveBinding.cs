namespace Erlang;

internal sealed class ProcessAliveBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal ProcessAliveBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!ProcessAliveNative.TryCapture(
            runtime,
            ProcessAliveNames.Module,
            ProcessAliveNames.Function,
            ProcessAliveNames.Arity,
            out kernel!
        ))
            throw new InvalidOperationException(ProcessAliveNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
