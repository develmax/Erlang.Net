namespace Erlang;

internal static partial class NativeMapMaterialization
{
    internal static MapTerm PublishCopied510(
        ProcessRuntime runtime,
        NativeMapMaterializedLayout original,
        KeyValuePair<Term, Term>[] physical,
        HamtViewNode? root,
        KeyValuePair<Term, Term>[] canonical,
        KeyValuePair<Term, Term>[] arithmetic,
        TupleTerm? flatKeys
    )
    {
        if (!original.Matches(runtime))
            throw new NotSupportedException(NativeMapCopyNames.ForeignDomain);
        var layout = new NativeMapMaterializedLayout(
            runtime,
            original.Domain,
            physical,
            root,
            original.HashRetention
        );
        var map = MapTerm.FromCopiedNativeLayout510(
            physical,
            canonical,
            arithmetic,
            flatKeys,
            root is null ? null : layout.Lookup,
            layout.EqualityPlan
        );
        layouts.Add(map, layout);

        return map;
    }
}
