namespace Erlang;

internal static class DirtyQueryNative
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
        if (owner is null || module != DirtyQueryNames.Module || function != DirtyQueryNames.Function || arity != DirtyQueryNames.Arity) return false;
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != DirtyQueryNames.Arity)
                throw new ArgumentException(DirtyQueryNames.Foreign);
            try
            {
                return new ValueTask<Term>(owner.ReadDirtyExecution423(context, arguments[0]) ? Term.A(DirtyQueryNames.True) : Term.A(DirtyQueryNames.False));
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
