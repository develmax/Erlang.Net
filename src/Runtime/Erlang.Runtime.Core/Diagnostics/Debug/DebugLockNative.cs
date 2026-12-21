namespace Erlang;

internal static class DebugLockNative
{
    // Exact !ERTS_ENABLE_LOCK_COUNT branches, erl_bif_info.c6302-6416.
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (owner is null || !owner.HasDisabledLockCounting419 || module != DebugLockNames.Module || !DebugLockNames.Signatures.Contains((function, arity))) return false;
        body = (context, arguments) =>
        {
            owner.RequireDebugLocksActor419(context);
            if (arguments.Count != arity) throw new ArgumentException(DebugLockNames.Foreign);
            if (function == DebugLockNames.Control && arity == 2)
                return owner.ScheduleDirtyNative419(
                    context,
                    DirtyNativeKind.Cpu,
                    module,
                    function,
                    arguments,
                    static (_, _) => throw new ErlangException(ErlangErrorReasons.BadArgument)
                );
            if (function == DebugLockNames.Control)
                throw context.CaptureNativeFailure(
                    new ErlangException(ErlangErrorReasons.BadArgument),
                    module,
                    function,
                    arguments
                );

            return owner.ScheduleDirtyNative419(
                context,
                DirtyNativeKind.Cpu,
                module,
                function,
                arguments,
                static (_, _) => Term.A(DebugLockNames.Error)
            );
        };

        return true;
    }
}
