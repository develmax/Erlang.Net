namespace Erlang;

internal sealed class DebugSharingBinding
{
    internal DebugSharingBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!DebugSharingNative.TryCapture(
            runtime,
            DebugSharingNames.Module,
            function,
            arity,
            out ErlangFunction body
        ))
            throw new ArgumentException(DebugSharingNames.Arity);
        Invoke = body;
        Body = Call;
    }

    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Invoke { get; }
    internal ErlangFunction Body { get; }

    private ValueTask<Term> Call(ProcessContext context, IReadOnlyList<Term> arguments) => Invoke(context, arguments);
}
