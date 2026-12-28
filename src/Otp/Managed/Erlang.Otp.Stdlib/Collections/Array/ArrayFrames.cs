using static Erlang.ArrayNames;

namespace Erlang;

internal static class ArrayFrames
{
    internal static CollectionFrame At(string name, int arity, int line) => new(
        Module,
        name,
        arity,
        line
    );

    internal static ErlangException Bad(ProcessContext context, CollectionFrame frame)
        => frame.Error(context, Term.A(ErlangErrorReasons.BadArgument));

    internal static readonly CollectionFrame NewSizeError = At(New, 2, 312);
    internal static readonly CollectionFrame OptionError = At("new_1", 4, 335);
    internal static readonly CollectionFrame SizeError = At(Size, 1, 392);
    internal static readonly CollectionFrame DefaultError = At(Default, 1, 416);
    internal static readonly CollectionFrame FixClause = At(Fix, 1, 442);
    internal static readonly CollectionFrame IsFixClause = At(IsFix, 1, 463);
    internal static readonly CollectionFrame RelaxClause = At(Relax, 1, 484);
    internal static readonly CollectionFrame ResizeCall = At(Resize, 1, 510);
    internal static readonly CollectionFrame ResizeError = At(Resize, 2, 559);
    internal static readonly CollectionFrame SetBounds = At(Set, 3, 688);
    internal static readonly CollectionFrame SetError = At(Set, 3, 716);
    internal static readonly CollectionFrame ShiftError = At(Shift, 2, 820);
    internal static readonly CollectionFrame SliceError = At(Slice, 3, 887);
    internal static readonly CollectionFrame AppendError = At(Append, 2, 937);
    internal static readonly CollectionFrame PrependClause = At(Prepend, 2, 958);
    internal static readonly CollectionFrame PrependCall = At(Prepend, 2, 960);
    internal static readonly CollectionFrame GetBounds = At(Get, 2, 997);
    internal static readonly CollectionFrame GetError = At(Get, 2, 1002);
    internal static readonly CollectionFrame ResetBounds = At(Reset, 2, 1052);
    internal static readonly CollectionFrame ResetError = At(Reset, 2, 1057);
    internal static readonly CollectionFrame ConcatListCase = new(
        "lists",
        "foldl",
        3,
        2464
    );
    internal static readonly CollectionFrame ConcatFirst = new(
        "lists",
        "foldl",
        3,
        2465
    );
    internal static readonly CollectionFrame ConcatTail = new(
        "lists",
        "foldl_1",
        3,
        2469
    );
    internal static readonly CollectionFrame ConcatNext = new(
        "lists",
        "foldl_1",
        3,
        2470
    );
    internal static readonly CollectionFrame ConcatError = At(Concat, 2, 1117);
    internal static readonly CollectionFrame ConcatListError = At(Concat, 1, 1143);
    internal static readonly CollectionFrame ListCall = At(FromList, 2, 1218);
    internal static readonly CollectionFrame ListError = At(FromList, 2, 1225);
    internal static readonly CollectionFrame ListTailError = At("from_list_1", 6, 1247);
    internal static readonly CollectionFrame InitialCall = At(From, 3, 1341);
    internal static readonly CollectionFrame FromCall = At(From, 3, 1342);
    internal static readonly CollectionFrame FromError = At(From, 3, 1349);
    internal static readonly CollectionFrame NextCall = At("from_fun_1", 7, 1367);
    internal static readonly CollectionFrame GeneratorError = At("from_fun_1", 7, 1369);
    internal static readonly CollectionFrame PairsCall = At(FromOrddict, 2, 1449);
    internal static readonly CollectionFrame PairsError = At(FromOrddict, 2, 1456);
    internal static readonly CollectionFrame PairCall = At("from_orddict_0", 5, 1485);
    internal static readonly CollectionFrame PairShape = At("from_orddict_0", 5, 1488);
    internal static readonly CollectionFrame PairOrder = At("from_orddict_1", 6, 1503);
    internal static readonly CollectionFrame MapCall = At(Map, 2, 1584);
    internal static readonly CollectionFrame MapCallback = At("-map/2-fun-0-", 4, 1584);
    internal static readonly CollectionFrame MapError = At(Map, 2, 1587);
    internal static readonly CollectionFrame SparseMapCall = At(SparseMap, 2, 1605);
    internal static readonly CollectionFrame SparseMapCallback = At("-sparse_map/2-fun-0-", 4, 1605);
    internal static readonly CollectionFrame SparseMapError = At(SparseMap, 2, 1608);
    internal static readonly CollectionFrame SparseSizeCall = At(SparseSize, 1, 1957);
    internal static readonly CollectionFrame UpgradeCall = At(Upgrade, 1, 2360);
    internal static readonly CollectionFrame UpgradeError = At(Upgrade, 1, 2366);
    internal static readonly CollectionFrame LegacyDiv = At("old_sparse_foldl_1", 6, 2369);
    internal static readonly CollectionFrame LegacyLeaf = At("old_sparse_foldl_3", 7, 2382);
}
