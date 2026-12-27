namespace Erlang;

internal static class DirectOtpServer
{
    // OTP optimizes the defaulted map read with a variable map and
    // literal key. Its badmap branch reports the enclosing function with
    // no source location. Valid reads still use the selected maps library.
    internal static void RequireMap(
        ProcessContext context,
        string module,
        string function,
        int arity,
        Term map
    )
    {
        if (map is MapTerm)
            return;
        var frame = new ErlangExecutionFrame(
            module,
            function,
            arity,
            context.CaptureExecutionChain(),
            SourceLocation: Nil.Value
        );
        var reason = Term.Tuple(Term.A(ErlangErrorReasons.BadMap), map);
        throw RuntimeExceptionCapture.Source(context, new ErlangException(reason), frame);
    }

    // A failed node/1 in a guard skips the clause. Use the selected erlang
    // implementation so local and external process identities stay distinct.
    internal static async ValueTask<bool> RemoteNode(ProcessContext context, Term value)
    {
        try
        {
            var target = await context.Runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ErlangProcessQueryNames.Node,
                [value]
            );
            var current = await context.Runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ErlangProcessQueryNames.Node,
                []
            );

            return !target.Equals(current);
        }
        catch (ErlangException error) when (error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
        {
            return false;
        }
    }
}
