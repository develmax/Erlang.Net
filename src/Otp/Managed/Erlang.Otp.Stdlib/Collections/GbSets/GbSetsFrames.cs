using static Erlang.GbTreeNames;
using static Erlang.GbSetsNames;

namespace Erlang;

internal static class GbSetsFrames
{
    private static CollectionFrame At(string name, int arity, int line) => new(
        Module,
        name,
        arity,
        line
    );

    internal static readonly CollectionFrame SizeClause = At(Size, 1, 198);
    internal static readonly CollectionFrame EqualClause = At(IsEqual, 2, 221);
    internal static readonly CollectionFrame EqualCall = At(IsEqual, 2, 222);
    internal static readonly CollectionFrame EqualNode = At("is_equal_1", 2, 232);
    internal static readonly CollectionFrame EqualLeft = At("is_equal_1", 2, 235);
    internal static readonly CollectionFrame MemberClause = At(IsMember, 2, 283);
    internal static readonly CollectionFrame FindMember = At("is_member_1", 2, 286);
    internal static readonly CollectionFrame InsertClause = At(Insert, 2, 318);
    internal static readonly GbMutationFrames InsertPath = new(
        At(Insert, 2, 320),
        At("insert_1", 3, 323),
        At("insert_1", 3, 340),
        At("insert_1", 3, 361)
    );
    internal static readonly CollectionFrame BalanceClause = At(Balance, 1, 395);
    internal static readonly CollectionFrame BalanceList = At("balance_unchecked", 2, 399);
    internal static readonly GbBalanceFrames BalancePath = new(
        At(Balance, 1, 396),
        At("balance_list_unchecked", 2, 402),
        At("balance_list_unchecked_1", 2, 405),
        At("balance_list_unchecked_1", 2, 407),
        At("balance_list_unchecked_1", 2, 408)
    );
    internal static readonly CollectionFrame AddCall = At(Add, 2, 469);
    internal static readonly CollectionFrame OrderCall = At(FromList, 1, 493);
    internal static readonly CollectionFrame LengthCall = At(FromOrdset, 1, 514);
    internal static readonly GbBalanceFrames CheckedPath = new(
        At(FromOrdset, 1, 515),
        At("balance_list_checked", 2, 417),
        At("balance_list_checked_1", 2, 420),
        At("balance_list_checked_1", 2, 422),
        At("balance_list_checked_1", 2, 427),
        At("balance_list_checked_1", 2, 425),
        At("balance_list_checked_1", 2, 432),
        NotOrdset
    );
    internal static readonly CollectionFrame DeleteAnyCall = At(DeleteAny, 2, 548);
    internal static readonly CollectionFrame DeleteClause = At(Delete, 2, 574);
    internal static readonly GbMutationFrames DeletePath = new(
        At(Delete, 2, 575),
        At("delete_1", 2, 578),
        At("delete_1", 2, 581),
        At("delete_1", 2, 577)
    );
    internal static readonly CollectionFrame TakeSmallestClause = At(TakeSmallest, 1, 615);
    internal static readonly CollectionFrame TakeSmallestCall = At(TakeSmallest, 1, 616);
    internal static readonly CollectionFrame MinimumSize = At(TakeSmallest, 1, 617);
    internal static readonly CollectionFrame MinimumPending = At("take_smallest1", 1, 622);
    internal static readonly CollectionFrame PopMinimum = At("take_smallest1", 1, 619);
    internal static readonly CollectionFrame SmallestClause = At(Smallest, 1, 641);
    internal static readonly CollectionFrame Minimum = At("smallest_1", 1, 644);
    internal static readonly CollectionFrame TakeLargestClause = At(TakeLargest, 1, 670);
    internal static readonly CollectionFrame TakeLargestCall = At(TakeLargest, 1, 671);
    internal static readonly CollectionFrame MaximumSize = At(TakeLargest, 1, 672);
    internal static readonly CollectionFrame MaximumPending = At("take_largest1", 1, 677);
    internal static readonly CollectionFrame PopMaximum = At("take_largest1", 1, 674);
    internal static readonly CollectionFrame LargestClause = At(Largest, 1, 696);
    internal static readonly CollectionFrame Maximum = At("largest_1", 1, 699);
    internal static readonly CollectionFrame SmallerClause = At(Smaller, 2, 727);
    internal static readonly CollectionFrame SmallerPending = At("smaller_1", 2, 733);
    internal static readonly CollectionFrame FindSmaller = At("smaller_1", 2, 730);
    internal static readonly CollectionFrame LargerClause = At(Larger, 2, 767);
    internal static readonly CollectionFrame LargerPending = At("larger_1", 2, 773);
    internal static readonly CollectionFrame FindLarger = At("larger_1", 2, 770);
    internal static readonly CollectionFrame ListClause = At(ToList, 1, 794);
    internal static readonly CollectionFrame ListNode = At(ToList, 2, 799);
    internal static readonly CollectionFrame ListPending = At(ToList, 2, 800);
    internal static readonly GbIteratorFrames IteratorPath = new(
        At(Iterator, 2, 837),
        At(IteratorFrom, 3, 891),
        At(Next, 1, 934),
        At("iterator_1", 2, 845),
        At("iterator_r", 2, 852),
        At("iterator_from_1", 3, 896),
        At("iterator_from_r", 3, 905),
        At(Iterator, 2, 838),
        At(Iterator, 2, 840),
        At(IteratorFrom, 3, 892),
        At(IteratorFrom, 3, 894),
        At(Next, 1, 935),
        At(Next, 1, 937)
    );
    internal static readonly CollectionFrame UnionSwapped = At(Union, 2, 986);
    internal static readonly CollectionFrame UnionFirst = At(Union, 2, 988);
    internal static readonly CollectionFrame UnionSmall = At(Union, 4, 996);
    internal static readonly CollectionFrame UnionSecond = At(Union, 4, 1000);
    internal static readonly CollectionFrame IntersectionSwapped = At(Intersection, 2, 1140);
    internal static readonly CollectionFrame IntersectionFirst = At(Intersection, 2, 1142);
    internal static readonly CollectionFrame IntersectionSmall = At(Intersection, 4, 1145);
    internal static readonly CollectionFrame IntersectionSecond = At(Intersection, 4, 1149);
    internal static readonly CollectionFrame DifferenceFirst = At(Difference, 2, 1299);
    internal static readonly CollectionFrame DifferenceSmall = At(Difference, 4, 1302);
    internal static readonly CollectionFrame DifferenceSecond = At(Difference, 4, 1306);
    internal static readonly CollectionFrame SubsetFirst = At(IsSubset, 2, 1367);
    internal static readonly CollectionFrame SubsetSmall = At(IsSubset, 4, 1370);
    internal static readonly CollectionFrame SubsetSecond = At(IsSubset, 4, 1374);
    internal static readonly GbBalanceFrames UnionLeftEmpty = new(
        At("union_2", 4, 1059),
        At("balance_revlist", 2, 1069),
        At("balance_revlist_1", 2, 1072),
        At("balance_revlist_1", 2, 1074),
        At("balance_revlist_1", 2, 1075)
    );
    internal static readonly GbBalanceFrames UnionRightEmpty = UnionLeftEmpty with { Caller = At("union_2", 4, 1061) };
    internal static readonly GbBalanceFrames DifferenceLeftEmpty = UnionLeftEmpty with { Caller = At("difference_2", 4, 1336) };
    internal static readonly GbBalanceFrames DifferenceRightEmpty = UnionLeftEmpty with { Caller = At("difference_2", 4, 1338) };

    internal static readonly CollectionFrame UnionClause = At(Union, 2, 985);
    internal static readonly CollectionFrame UnionMany = At(Union, 1, 1105);
    internal static readonly CollectionFrame UnionTail = At("union_list", 2, 1109);
    internal static readonly CollectionFrame UnionCall = At("union_list", 2, 1110);
    internal static readonly CollectionFrame IntersectionClause = At(Intersection, 2, 1139);
    internal static readonly CollectionFrame IntersectionMany = At(Intersection, 1, 1210);
    internal static readonly CollectionFrame IntersectionTail = At("intersection_list", 2, 1213);
    internal static readonly CollectionFrame IntersectionCall = At("intersection_list", 2, 1214);
    internal static readonly CollectionFrame DisjointClause = At(IsDisjoint, 2, 1242);
    internal static readonly CollectionFrame DisjointNode = At("is_disjoint_1", 2, 1247);
    internal static readonly CollectionFrame DifferenceClause = At(Difference, 2, 1297);
    internal static readonly CollectionFrame SubsetClause = At(IsSubset, 2, 1365);
    internal static readonly CollectionFrame FilterClause = At(Filter, 2, 1454);
    internal static readonly CollectionFrame FilterCall = At(Filter, 2, 1455);
    internal static readonly CollectionFrame FilterPending = At("-filter/2-lc$^0/1-0-", 2, 1455);
    internal static readonly CollectionFrame FilterPredicate = At("-filter/2-lc$^0/1-0-", 2, 1455);
    internal static readonly CollectionFrame MapClause = At(Map, 2, 1476);
    internal static readonly CollectionFrame MapCall = At(Map, 2, 1477);
    internal static readonly CollectionFrame MapNode = At("map_1", 3, 1479);
    internal static readonly CollectionFrame MapCallback = At("map_1", 3, 1480);
    internal static readonly CollectionFrame MapRight = At("map_1", 3, 1480);
    internal static readonly CollectionFrame FilterMapClause = At(FilterMap, 2, 1519);
    internal static readonly CollectionFrame FilterMapCall = At(FilterMap, 2, 1520);
    internal static readonly CollectionFrame FilterMapNode = At("filtermap_1", 3, 1522);
    internal static readonly CollectionFrame FilterMapCallback = At("filtermap_1", 3, 1523);
    internal static readonly CollectionFrame FilterMapKeep = At("filtermap_1", 3, 1525);
    internal static readonly CollectionFrame FilterMapReplace = At("filtermap_1", 3, 1527);
    internal static readonly CollectionFrame FilterMapDrop = At("filtermap_1", 3, 1529);
    internal static readonly CollectionFrame FoldClause = At(Fold, 3, 1554);
    internal static readonly CollectionFrame FoldLeft = At("fold_1", 3, 1558);
    internal static readonly CollectionFrame FoldCallback = At("fold_1", 3, 1559);
}
