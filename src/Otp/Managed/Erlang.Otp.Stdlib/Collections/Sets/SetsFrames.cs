using static Erlang.SetsNames;

namespace Erlang;

internal static class SetsFrames
{
    private static CollectionFrame At(string function, int arity, int line) => new(
        Module,
        function,
        arity,
        line
    );

    internal static readonly CollectionFrame NewOption = At(New, 1, 203);
    internal static readonly CollectionFrame FromListOption = At(FromList, 2, 245);
    internal static readonly CollectionFrame MapFromKeys = At(FromList, 1, 225);
    internal static readonly CollectionFrame SizeClause = At(Size, 1, 300);
    internal static readonly CollectionFrame EmptyClause = At(IsEmpty, 1, 318);
    internal static readonly CollectionFrame EqualSizes = At(IsEqual, 2, 346);
    internal static readonly CollectionFrame ListClause = At(ToList, 1, 374);
    internal static readonly CollectionFrame MemberClause = At(IsElement, 2, 395);
    internal static readonly CollectionFrame AddClause = At(AddElement, 2, 426);
    internal static readonly CollectionFrame DeleteClause = At(DelElement, 2, 456);
    internal static readonly CollectionFrame UnionSizes = At(Union, 2, 506);
    internal static readonly CollectionFrame UnionClause = At(Union, 1, 534);
    internal static readonly CollectionFrame UnionHead = At(Union, 1, 535);
    internal static readonly CollectionFrame UnionTail = At("union1", 2, 540);
    internal static readonly CollectionFrame UnionNext = At("union1", 2, 541);
    internal static readonly CollectionFrame IntersectionSizes = At(Intersection, 2, 579);
    internal static readonly CollectionFrame IntersectionClause = At(Intersection, 1, 640);
    internal static readonly CollectionFrame IntersectionHead = At(Intersection, 1, 641);
    internal static readonly CollectionFrame IntersectionTail = At("intersection1", 2, 645);
    internal static readonly CollectionFrame IntersectionNext = At("intersection1", 2, 646);
    internal static readonly CollectionFrame DisjointSizes = At(IsDisjoint, 2, 681);
    internal static readonly CollectionFrame SubtractPredicate = At("-subtract/2-fun-0-", 2, 742);
    internal static readonly CollectionFrame FoldClause = At(Fold, 3, 838);
    internal static readonly CollectionFrame MapFold = At("fold_1", 3, 846);
    internal static readonly CollectionFrame FilterClause = At(Filter, 2, 868);
    internal static readonly CollectionFrame MapFilter = At(Filter, 2, 871);
    internal static readonly CollectionFrame MapPredicate = At("-filter/2-lc$^0/1-0-", 2, 871);
    internal static readonly CollectionFrame MapClause = At(Map, 2, 893);
    internal static readonly CollectionFrame MapTransform = At(Map, 2, 896);
    internal static readonly CollectionFrame MapCallback = At("-map/2-lc$^0/1-0-", 2, 896);
    internal static readonly CollectionFrame LinearMap = At("-map/2-fun-1-", 3, 898);
    internal static readonly CollectionFrame FilterMapClause = At(FilterMap, 2, 937);
    internal static readonly CollectionFrame MapFilterMap = At(FilterMap, 2, 938);
    internal static readonly CollectionFrame LinearFilterMap = At("-filtermap/2-fun-0-", 3, 941);
    internal static readonly CollectionFrame FoldSegments = At("fold_segs", 4, 979);
    internal static readonly CollectionFrame FoldSegment = At("fold_seg", 4, 983);
    internal static readonly CollectionFrame FoldBucket = At("fold_bucket", 3, 987);
    internal static readonly CollectionFrame FilterSet = At("filter_set", 2, 992);
    internal static readonly CollectionFrame FilterSegments = At("filter_seg_list", 4, 997);
    internal static readonly CollectionFrame FilterBuckets = At("filter_bkt_list", 4, 1003);
    internal static readonly CollectionFrame FilterBucket = At("filter_bucket", 4, 1009);
    internal static readonly CollectionFrame ListFilterMap = new(
        ListModuleNames.Module,
        "filtermap_1",
        2,
        2608
    );
}
