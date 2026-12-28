using static Erlang.GbTreeNames;
using static Erlang.GbTreesNames;

namespace Erlang;

internal static class GbTreesFrames
{
    internal static CollectionFrame At(string name, int arity, int line) => new(
        Module,
        name,
        arity,
        line
    );

    internal static readonly CollectionFrame SizeClause = At(Size, 1, 166);
    internal static readonly CollectionFrame LookupClause = At(Lookup, 2, 187);
    internal static readonly CollectionFrame FindLookup = At("lookup_1", 2, 197);
    internal static readonly CollectionFrame DefinedClause = At(IsDefined, 2, 227);
    internal static readonly CollectionFrame FindDefined = At("is_defined_1", 2, 230);
    internal static readonly CollectionFrame GetClause = At(Get, 2, 258);
    internal static readonly CollectionFrame FindGet = At("get_1", 2, 261);
    internal static readonly CollectionFrame UpdateClause = At(Update, 3, 288);
    internal static readonly GbMutationFrames UpdatePath = new(
        At(Update, 3, 289),
        At("update_1", 3, 295),
        At("update_1", 3, 297),
        At("update_1", 3, 294)
    );
    internal static readonly CollectionFrame InsertClause = At(Insert, 3, 320);
    internal static readonly GbMutationFrames InsertPath = new(
        At(Insert, 3, 322),
        At("insert_1", 4, 325),
        At("insert_1", 4, 342),
        At("insert_1", 4, 363)
    );
    internal static readonly CollectionFrame EnterCall = At(Enter, 3, 387);
    internal static readonly CollectionFrame BalanceClause = At(Balance, 1, 430);
    internal static readonly CollectionFrame BalanceList = At(Balance, 2, 434);
    internal static readonly GbBalanceFrames BalancePath = new(
        At(Balance, 1, 431),
        At("balance_list_unchecked", 2, 437),
        At("balance_list_unchecked_1", 2, 440),
        At("balance_list_unchecked_1", 2, 442),
        At("balance_list_unchecked_1", 2, 443)
    );
    internal static readonly CollectionFrame OrderCall = At(FromList, 1, 491);
    internal static readonly CollectionFrame PairsCall = new(
        OrddictNames.Module,
        OrddictNames.FromList,
        1,
        131
    );
    internal static readonly CollectionFrame ReversePairs = new(
        OrddictNames.Module,
        "reverse_pairs",
        2,
        612
    );
    internal static readonly CollectionFrame LengthCall = At(FromOrddict, 1, 511);
    internal static readonly GbBalanceFrames CheckedPath = new(
        At(FromOrddict, 1, 512),
        At("balance_list_checked", 2, 452),
        At("balance_list_checked_1", 2, 455),
        At("balance_list_checked_1", 2, 457),
        At("balance_list_checked_1", 2, 462),
        At("balance_list_checked_1", 2, 460),
        At("balance_list_checked_1", 2, 467),
        NotOrddict
    );
    internal static readonly CollectionFrame DeleteAnyCall = At(DeleteAny, 2, 541);
    internal static readonly CollectionFrame DeleteClause = At(Delete, 2, 565);
    internal static readonly GbMutationFrames DeletePath = new(
        At(Delete, 2, 566),
        At("delete_1", 2, 571),
        At("delete_1", 2, 574),
        At("delete_1", 2, 570)
    );
    internal static readonly CollectionFrame TakeAnyCall = At(TakeAny, 2, 614);
    internal static readonly CollectionFrame TakeClause = At(Take, 2, 645);
    internal static readonly GbMutationFrames TakePath = new(
        At(Take, 2, 646),
        At("take_1", 2, 650),
        At("take_1", 2, 653),
        At("take_1", 2, 649)
    );
    internal static readonly CollectionFrame TakeSmallestClause = At(TakeSmallest, 1, 684);
    internal static readonly CollectionFrame TakeSmallestCall = At(TakeSmallest, 1, 685);
    internal static readonly CollectionFrame MinimumPending = At("take_smallest1", 1, 691);
    internal static readonly CollectionFrame PopMinimum = At("take_smallest1", 1, 688);
    internal static readonly CollectionFrame SmallestClause = At(Smallest, 1, 711);
    internal static readonly CollectionFrame Minimum = At("smallest_1", 1, 714);
    internal static readonly CollectionFrame TakeLargestClause = At(TakeLargest, 1, 743);
    internal static readonly CollectionFrame TakeLargestCall = At(TakeLargest, 1, 744);
    internal static readonly CollectionFrame MaximumPending = At("take_largest1", 1, 750);
    internal static readonly CollectionFrame PopMaximum = At("take_largest1", 1, 747);
    internal static readonly CollectionFrame LargestClause = At(Largest, 1, 770);
    internal static readonly CollectionFrame Maximum = At("largest_1", 1, 773);
    internal static readonly CollectionFrame SmallerClause = At(Smaller, 2, 803);
    internal static readonly CollectionFrame SmallerPending = At("smaller_1", 2, 809);
    internal static readonly CollectionFrame FindSmaller = At("smaller_1", 2, 806);
    internal static readonly CollectionFrame LargerClause = At(Larger, 2, 841);
    internal static readonly CollectionFrame LargerPending = At("larger_1", 2, 847);
    internal static readonly CollectionFrame FindLarger = At("larger_1", 2, 844);
    internal static readonly CollectionFrame ListClause = At(ToList, 1, 874);
    internal static readonly CollectionFrame ListNode = At(ToList, 2, 879);
    internal static readonly CollectionFrame ListPending = At(ToList, 2, 880);
    internal static readonly CollectionFrame KeysClause = At(Keys, 1, 901);
    internal static readonly CollectionFrame KeysNode = At(Keys, 2, 904);
    internal static readonly CollectionFrame KeysPending = At(Keys, 2, 905);
    internal static readonly CollectionFrame ValuesClause = At(Values, 1, 927);
    internal static readonly CollectionFrame ValuesNode = At(Values, 2, 930);
    internal static readonly CollectionFrame ValuesPending = At(Values, 2, 931);
    internal static readonly GbIteratorFrames IteratorPath = new(
        At(Iterator, 2, 970),
        At(IteratorFrom, 3, 1025),
        At(Next, 1, 1070),
        At("iterator_1", 2, 978),
        At("iterator_r", 2, 985),
        At("iterator_from_1", 3, 1030),
        At("iterator_from_r", 3, 1039),
        At(Iterator, 2, 971),
        At(Iterator, 2, 973),
        At(IteratorFrom, 3, 1026),
        At(IteratorFrom, 3, 1028),
        At(Next, 1, 1071),
        At(Next, 1, 1073)
    );
    internal static readonly CollectionFrame MapClause = At(Map, 2, 1098);
    internal static readonly CollectionFrame MapCall = At(Map, 2, 1099);
    internal static readonly CollectionFrame MapNode = At("map_1", 2, 1101);
    internal static readonly CollectionFrame MapCallback = At("map_1", 2, 1103);
    internal static readonly CollectionFrame MapLeft = At("map_1", 2, 1103);
    internal static readonly CollectionFrame MapRight = At("map_1", 2, 1103);
}
