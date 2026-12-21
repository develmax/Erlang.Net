namespace Erlang;

internal sealed class DebugCodeBinding
{
    internal DebugCodeBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!DebugCodeNative.TryCapture(
            runtime,
            DebugCodeNames.Module,
            function,
            arity,
            out ErlangFunction invoke
        ))
            throw new NotSupportedException(DebugCodeNames.Profile);
        Invoke = invoke;
        Body = Call;
    }

    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Invoke { get; }
    internal ErlangFunction Body { get; }

    private ValueTask<Term> Call(ProcessContext context, IReadOnlyList<Term> arguments) => Invoke(context, arguments);
}
