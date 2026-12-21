namespace Erlang;

internal static class ErtsInternalScalarNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        if (owner is not null && module == ErtsInternalScalarNativeNames.Module
            && ((arity == 2 && function is ErtsInternalScalarNativeNames.BinaryInteger or ErtsInternalScalarNativeNames.ListInteger)
                || (arity == 0 && function is ErtsInternalScalarNativeNames.TimeUnit or ErtsInternalScalarNativeNames.PerformanceUnit)))
        {
            body = (context, arguments) =>
            {
                if (!ReferenceEquals(context.Runtime, owner) || !ReferenceEquals(context.Runtime.Modules, owner.Modules))
                    throw new InvalidOperationException(ErtsInternalScalarNativeNames.Foreign);
                owner.ThrowIfHalted();
                context.Cancellation.ThrowIfCancellationRequested();

                return ValueTask.FromResult(function switch
                {
                    ErtsInternalScalarNativeNames.BinaryInteger => ErtsInternalIntegerFast.Binary(context, arguments[0], arguments[1]),
                    ErtsInternalScalarNativeNames.ListInteger => ErtsInternalIntegerFast.List(context, arguments[0], arguments[1]),
                    ErtsInternalScalarNativeNames.TimeUnit => Term.I(ErlangClockUnits.NativeFrequency),
                    _ => new Integer(ErlangClockUnits.PerformanceFrequency)
                });
            };

            return true;
        }
        body = null!;

        return false;
    }
}
