namespace Erlang;

internal static class ProcessSpawnRequestErrorMetadata
{
    internal static Term? Location(
        ProcessContext context,
        IReadOnlyList<Term> arguments,
        string function,
        bool badOption
    )
    {
        RuntimeNativeMetadataImage? image = context.Runtime.NativeMetadataImage527;
        if (function != ProcessSpawnRequestNames.Function)
            return null;

        // OTP 29.2.1 erlang.erl:11112-11120,11152-11167,11215-11228,
        // 11268-11283,11455-11468. The node forms use different catch
        // helpers from the direct local request BIF wrapper.
        return arguments.Count switch
        {
            1 when arguments[0] is FunctionTerm { Arity: 0 }
                => image?.InheritedErrorLocation545 ?? ErlangErrorHelperMetadata.InheritedInfo,
            2 when arguments[0] is FunctionTerm { Arity: 0 } || arguments[1] is FunctionTerm { Arity: 0 }
                => image?.InheritedErrorLocation545 ?? ErlangErrorHelperMetadata.InheritedInfo,
            3 => image?.ErrorInfoLocation545 ?? PortErrorSourceLocations.ErrorWithInfo,
            4 when arguments[2] is Atom => image?.ErrorInfoLocation545 ?? PortErrorSourceLocations.ErrorWithInfo,
            4 when badOption => image?.BadargCauseLocation545 ?? PortErrorSourceLocations.BadArgumentWithCause,
            5 when arguments[0] is Atom node && node.Name == context.Runtime.Node
                => image?.InheritedErrorLocation545 ?? ErlangErrorHelperMetadata.InheritedInfo,
            _ => image?.BadargInfoLocation545 ?? ErlangErrorHelperMetadata.BadArgumentWithInfo
        };
    }
}
