namespace Erlang;

internal sealed class InternalSystemTaskBinding
{
    internal ProcessRuntime Runtime { get; }
    internal string Function { get; }
    internal int Arity { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal InternalSystemTaskBinding(ProcessRuntime runtime, string function, int arity)
    {
        Runtime = runtime;
        Function = function;
        Arity = arity;
        if (!InternalSystemTaskNative.TryCapture(
            runtime,
            SystemTaskNames.Module,
            function,
            arity,
            out kernel!
        ))
            throw new InvalidOperationException(SystemTaskNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
