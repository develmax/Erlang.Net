namespace Erlang;

internal sealed class BeamfileMd5Binding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal BeamfileMd5Binding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        if (!BeamfileMd5Native.TryCapture(
            runtime,
            BeamfileMd5Names.Module,
            BeamfileMd5Names.Function,
            BeamfileMd5Names.Arity,
            out kernel!
        ))
            throw new InvalidOperationException(BeamfileMd5Names.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
