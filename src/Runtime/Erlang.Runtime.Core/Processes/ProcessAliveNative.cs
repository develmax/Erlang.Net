namespace Erlang;

internal static class ProcessAliveNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (owner is null || module != ProcessAliveNames.Module || function != ProcessAliveNames.Function || arity != ProcessAliveNames.Arity) return false;
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != ProcessAliveNames.Arity)
                throw new InvalidOperationException(ProcessAliveNames.Foreign);
            try
            {
                return ValueTask.FromResult(owner.RequestProcessAlive425(context, arguments));
            }
            catch (ErlangException error)
            {
                throw context.CaptureNativeFailure(
                    error,
                    module,
                    function,
                    arguments
                );
            }
        };

        return true;
    }
}
