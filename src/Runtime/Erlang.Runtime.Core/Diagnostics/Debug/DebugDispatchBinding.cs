namespace Erlang;

internal sealed class DebugDispatchBinding
{
    internal DebugDispatchBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!DebugDispatchNative.TryCapture(
            runtime,
            DebugDispatchNames.Module,
            function,
            arity,
            out ErlangFunction body
        ))
            throw new ArgumentException(DebugDispatchNames.Arity);
        Invoke = body;
        Body = Call;
    }

    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Invoke { get; }
    internal ErlangFunction Body { get; }

    private ValueTask<Term> Call(ProcessContext context, IReadOnlyList<Term> arguments) => Invoke(context, arguments);
}
