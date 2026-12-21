namespace Erlang;

internal static class DebugCodeNative
{
    internal static bool TryCapture(
        ProcessRuntime? runtime,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (runtime is null || module != DebugCodeNames.Module || !DebugCodeNames.Signatures.Contains((function, arity))) return false;
        DebugCodeProfile? profile = BeamRegisterInterpreter.ManagedDebugCodeProfile427;
        if (profile is null) return false;
        body = (context, arguments) => ValueTask.FromResult(runtime.ReadDebugCode427(
            context,
            profile,
            function,
            arguments
        ));

        return true;
    }
}
