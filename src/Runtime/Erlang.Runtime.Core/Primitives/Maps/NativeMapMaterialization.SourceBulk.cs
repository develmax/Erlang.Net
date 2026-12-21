namespace Erlang;

internal static partial class NativeMapMaterialization
{
    internal static MapTerm BuildSourceBulk(
        ProcessRuntime runtime,
        IReadOnlyList<KeyValuePair<Term, Term>> physical,
        HamtViewNode root,
        HamtHashLeases ownership
    )
    {
        var retention = new NifNativeMapHashRetention(ownership);
        var layout = new NativeMapMaterializedLayout(
            runtime,
            runtime.NativeMapDomain505(),
            physical,
            root,
            retention
        );
        MapTerm raw = MapTerm.FromNativeLayout504(physical, layout.Lookup, layout.EqualityPlan);
        layouts.Add(raw, layout);
        // Keep the established ordinary-host facade only when it can represent
        // every actual occurrence. A physical duplicate must never disappear.
        var logical = new MapTerm(physical);
        if (logical.Entries.Count == physical.Count)
            return PublishLogicalEscape517(raw, logical);

        return raw;
    }
}
