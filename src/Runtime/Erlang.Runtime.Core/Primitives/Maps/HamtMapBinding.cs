namespace Erlang;

internal sealed class HamtMapBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }
    private readonly ErlangFunction kernel;

    internal HamtMapBinding(
        ProcessRuntime runtime,
        string module,
        string function,
        int arity
    )
    {
        Runtime = runtime;
        if (!HamtMapNative.TryCapture(
            runtime,
            module,
            function,
            arity,
            out kernel!
        ))
            throw new ArgumentException(HamtNativeNames.Foreign);
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments) => kernel(context, arguments);
}
