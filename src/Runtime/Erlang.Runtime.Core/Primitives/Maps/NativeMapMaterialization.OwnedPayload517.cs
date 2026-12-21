namespace Erlang;

internal static partial class NativeMapMaterialization
{
    internal static MapTerm PublishOwned517(
        ProcessRuntime runtime,
        object domain,
        OwnedMapPayload payload,
        TupleTerm? flatKeys,
        HamtViewNode? root,
        NifNativeMapHashRetention? retention,
        bool logicalOrigin
    )
    {
        var layout = new NativeMapMaterializedLayout(
            runtime,
            domain,
            payload,
            root,
            retention
        );
        Func<Term, (bool Found, Term? Value)> lookup = root is null ? new OwnedFlatMapLookup(payload.Physical).Find : layout.Lookup;
        var map = MapTerm.FromOwnedPayload517(
            payload,
            flatKeys,
            lookup,
            layout.EqualityPlan,
            logicalOrigin
        );
        layouts.Add(map, layout);

        return map;
    }
}
