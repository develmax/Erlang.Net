namespace Erlang;

internal sealed class AllocatorGatherBinding
{
    internal AllocatorGatherBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        if (!AllocatorGatherNative.TryCapture(
            runtime,
            AllocatorGatherNames.Module,
            function,
            arity,
            out ErlangFunction body
        ))
            throw new ArgumentException(AllocatorGatherNames.Arity);
        Invoke = body;
        Body = Call;
    }

    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Invoke { get; }
    internal ErlangFunction Body { get; }

    private ValueTask<Term> Call(ProcessContext context, IReadOnlyList<Term> arguments) => Invoke(context, arguments);
}
