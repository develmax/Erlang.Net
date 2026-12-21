namespace Erlang;

internal sealed class CheckProcessCodeBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal CheckProcessCodeBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!CheckProcessCodeNative.TryCapture(
            runtime,
            CheckProcessCodeNames.Module,
            CheckProcessCodeNames.Function,
            CheckProcessCodeNames.Arity,
            out kernel!
        ))
            throw new InvalidOperationException(CheckProcessCodeNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
