namespace Erlang;

internal sealed class InternalTraceBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal InternalTraceBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!InternalTraceNative.TryCapture(
            runtime,
            InternalTraceNames.Module,
            function,
            arity,
            out kernel!
        ))
            throw new InvalidOperationException(InternalTraceNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
