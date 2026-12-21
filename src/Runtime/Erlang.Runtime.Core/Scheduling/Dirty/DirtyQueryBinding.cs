namespace Erlang;

internal sealed class DirtyQueryBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal DirtyQueryBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!DirtyQueryNative.TryCapture(
            runtime,
            DirtyQueryNames.Module,
            DirtyQueryNames.Function,
            DirtyQueryNames.Arity,
            out kernel!
        ))
            throw new InvalidOperationException(DirtyQueryNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
