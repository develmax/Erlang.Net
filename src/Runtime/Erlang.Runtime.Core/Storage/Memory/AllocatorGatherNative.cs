namespace Erlang;

internal static class AllocatorGatherNative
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
        if (runtime is null || !NativeWordLayout.Supported || module != AllocatorGatherNames.Module || !AllocatorGatherNames.Signatures.Contains((function, arity))) return false;
        body = (context, arguments) =>
        {
            if (arguments.Count != 1) throw new InvalidOperationException(AllocatorGatherNames.Foreign);
            try
            {
                return ValueTask.FromResult(runtime.GatherAllocator434(context, arguments[0], function == AllocatorGatherNames.Carriers));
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
