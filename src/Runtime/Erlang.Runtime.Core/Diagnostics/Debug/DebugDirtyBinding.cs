namespace Erlang;

internal sealed class DebugDirtyBinding
{
    private readonly ErlangFunction kernel;
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal DebugDirtyBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!DebugDirtyNative.TryCapture(
            runtime,
            DebugDirtyNames.Module,
            function,
            arity,
            out kernel!
        ))
            throw new InvalidOperationException(DebugDirtyNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
