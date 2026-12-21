namespace Erlang;

internal sealed class DdllErrorBinding
{
    internal ProcessRuntime Runtime { get; }
    internal ErlangFunction Body { get; }

    internal DdllErrorBinding(ProcessRuntime runtime)
    {
        Runtime = runtime;
        Body = Invoke;
    }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        Runtime.RequireDdllErrorActor416(context);
        if (arguments.Count != 1) throw new ArgumentException(DdllErrorNames.Foreign);
        try
        {
            return ValueTask.FromResult(DdllErrorWindows.Format(arguments[0]));
        }
        catch (ErlangException error)
        {
            throw context.CaptureNativeFailure(
                error,
                DdllErrorNames.ModuleName,
                DdllErrorNames.Function,
                arguments
            );
        }
    }
}
