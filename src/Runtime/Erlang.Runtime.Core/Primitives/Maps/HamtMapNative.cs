namespace Erlang;

internal static class HamtMapNative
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
        if (owner is null || !NativeWordLayout.Supported || !HamtNativeNames.Signatures.Contains((module, function, arity))) return false;
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != arity)
                throw new InvalidOperationException(HamtNativeNames.Foreign);
            owner.RequireBeamfileActor418(context);
            owner.RequireHamtInput430(arguments[0]);
            try
            {
                Term result = function switch
                {
                    HamtNativeNames.Info => HamtIndexProtocol.Info(owner, arguments[0]),
                    HamtNativeNames.Children => HamtIndexProtocol.Children(owner, arguments[0]),
                    HamtNativeNames.Type => owner.ReadHamtTermType430(arguments[0]),
                    _ => throw new InvalidOperationException(HamtNativeNames.Foreign)
                };

                return ValueTask.FromResult(result);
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
