using static Erlang.DictNames;

namespace Erlang;

internal static class DictFrames
{
    private static CollectionFrame At(string function, int arity, int line) => new(
        Module,
        function,
        arity,
        line
    );

    internal static readonly CollectionFrame AppendRest = At("append_bkt", 3, 416);
    internal static readonly CollectionFrame AppendListRest = At("app_list_bkt", 3, 451);
    internal static readonly CollectionFrame UpdateRest = At("update_bkt", 3, 487);
    internal static readonly CollectionFrame UpdateInitialRest = At("update_bkt", 4, 527);
    internal static readonly CollectionFrame CounterRest = At("counter_bkt", 3, 565);
    internal static readonly CollectionFrame MapSegmentsRest = At("map_seg_list", 2, 736);
    internal static readonly CollectionFrame MapBucketsRest = At("map_bkt_list", 2, 740);
    internal static readonly CollectionFrame MapBucketRest = At("map_bucket", 2, 744);
    internal static readonly CollectionFrame IsKeySlot = At(IsKey, 2, 130);
    internal static readonly CollectionFrame FromListPair = At("-from_list/1-fun-0-", 2, 172);
    internal static readonly CollectionFrame SizeClause = At(Size, 1, 188);
    internal static readonly CollectionFrame EmptyClause = At(IsEmpty, 1, 206);
    internal static readonly CollectionFrame FetchSlot = At(Fetch, 2, 226);
    internal static readonly CollectionFrame FetchMissing = At(Fetch, 2, 230);
    internal static readonly CollectionFrame FindSlot = At(Find, 2, 257);
    internal static readonly CollectionFrame EraseSlot = At(Erase, 2, 301);
    internal static readonly CollectionFrame TakeSlot = At(Take, 2, 337);
    internal static readonly CollectionFrame StoreSlot = At(Store, 3, 374);
    internal static readonly CollectionFrame AppendSlot = At(Append, 3, 407);
    internal static readonly CollectionFrame AppendCall = At(Append, 3, 408);
    internal static readonly CollectionFrame AppendValue = At("append_bkt", 3, 414);
    internal static readonly CollectionFrame AppendListSlot = At(AppendList, 3, 442);
    internal static readonly CollectionFrame AppendListCall = At(AppendList, 3, 443);
    internal static readonly CollectionFrame AppendValues = At("app_list_bkt", 3, 449);
    internal static readonly CollectionFrame UpdateSlot = At(Update, 3, 476);
    internal static readonly CollectionFrame UpdateCall = At(Update, 3, 477);
    internal static readonly CollectionFrame UpdateMissing = At(Update, 3, 480);
    internal static readonly CollectionFrame UpdateFunction = At("update_bkt", 3, 484);
    internal static readonly CollectionFrame UpdateInitialSlot = At(Update, 4, 519);
    internal static readonly CollectionFrame UpdateInitialCall = At(Update, 4, 520);
    internal static readonly CollectionFrame UpdateInitialClause = At("update_bkt", 4, 524);
    internal static readonly CollectionFrame UpdateInitialFunction = At("update_bkt", 4, 525);
    internal static readonly CollectionFrame CounterClause = At(UpdateCounter, 3, 554);
    internal static readonly CollectionFrame CounterSlot = At(UpdateCounter, 3, 555);
    internal static readonly CollectionFrame CounterCall = At(UpdateCounter, 3, 556);
    internal static readonly CollectionFrame CounterValue = At("counter_bkt", 3, 563);
    internal static readonly CollectionFrame MergeLeft = At("-merge/3-fun-0-", 4, 663);
    internal static readonly CollectionFrame MergeRight = At("-merge/3-fun-2-", 4, 667);
    internal static readonly CollectionFrame GetSlot = At("get_slot", 2, 676);
    internal static readonly CollectionFrame OnBucket = At("on_bucket", 3, 695);
    internal static readonly CollectionFrame FoldRecord = At("fold_dict", 3, 710);
    internal static readonly CollectionFrame FoldSegments = At("fold_segs", 4, 715);
    internal static readonly CollectionFrame FoldSegment = At("fold_seg", 4, 719);
    internal static readonly CollectionFrame FoldBucketClause = At("fold_bucket", 3, 722);
    internal static readonly CollectionFrame FoldBucket = At("fold_bucket", 3, 723);
    internal static readonly CollectionFrame MapRecord = At("map_dict", 2, 729);
    internal static readonly CollectionFrame MapDict = At("map_dict", 2, 730);
    internal static readonly CollectionFrame MapSegments = At("map_seg_list", 2, 735);
    internal static readonly CollectionFrame MapBuckets = At("map_bkt_list", 2, 740);
    internal static readonly CollectionFrame MapBucketClause = At("map_bucket", 2, 743);
    internal static readonly CollectionFrame MapBucket = At("map_bucket", 2, 744);
    internal static readonly CollectionFrame FilterRecord = At("filter_dict", 2, 750);
    internal static readonly CollectionFrame FilterDict = At("filter_dict", 2, 751);
    internal static readonly CollectionFrame FilterSegments = At("filter_seg_list", 4, 756);
    internal static readonly CollectionFrame FilterBuckets = At("filter_bkt_list", 4, 762);
    internal static readonly CollectionFrame FilterBucketClause = At("filter_bucket", 4, 767);
    internal static readonly CollectionFrame FilterBucket = At("filter_bucket", 4, 768);
}
