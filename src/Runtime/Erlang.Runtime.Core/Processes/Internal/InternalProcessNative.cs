namespace Erlang;

internal static class InternalProcessNative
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
        if (owner is null || module != InternalProcessNames.Module) return false;
        bool matches = (function, arity) is
            (InternalProcessNames.GroupLeader, 2 or 3) or
            (InternalProcessNames.Display, 2) or
            (InternalProcessNames.Flag, 3) or
            (InternalProcessNames.Suspend, 2) or
            (InternalProcessNames.Monitor, 1 or 3);
        if (!matches) return false;
        body = async (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != arity)
                throw new InvalidOperationException(InternalProcessNames.Foreign);
            owner.RequireInternalProcessActor425(context);
            try
            {
                return function switch
                {
                    InternalProcessNames.GroupLeader => await owner.InternalGroupLeader425(context, arguments),
                    InternalProcessNames.Display => owner.RequestDisplay425(context, arguments),
                    InternalProcessNames.Flag => owner.RequestFlag425(context, arguments),
                    InternalProcessNames.Suspend => await owner.RequestSuspend425(context, arguments),
                    InternalProcessNames.Monitor => owner.InternalSystemMonitor425(arguments),
                    _ => throw new InvalidOperationException()
                };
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
