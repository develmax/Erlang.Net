using static Erlang.ArrayFrames;
using static Erlang.ArrayNames;

namespace Erlang;

internal sealed record ArrayFoldFrames(
    CollectionFrame BadArray,
    CollectionFrame BadRange,
    CollectionFrame BadSparseArray,
    CollectionFrame BadSparseCallback,
    CollectionFrame First,
    CollectionFrame Middle,
    CollectionFrame Leaf,
    CollectionFrame EmptyFirst,
    CollectionFrame EmptyMiddle,
    CollectionFrame EmptyLeaf
)
{
    internal static readonly ArrayFoldFrames Left = new(
        At(FoldLeft, 3, 1636),
        At(FoldLeft, 5, 1676),
        At(SparseFoldLeft, 3, 1754),
        At(SparseFoldLeft, 5, 1780),
        At("foldl_1", 8, 1691),
        At("foldl_2", 9, 1696),
        At("foldl_3", 6, 1706),
        At("foldl_4", 7, 1721),
        At("foldl_5", 8, 1726),
        At("foldl_6", 6, 1732)
    );

    internal static readonly ArrayFoldFrames Right = new(
        At(FoldRight, 3, 1801),
        At(FoldRight, 5, 1832),
        At(SparseFoldRight, 3, 1905),
        At(SparseFoldRight, 5, 1931),
        At("foldr_1", 8, 1846),
        At("foldr_2", 9, 1851),
        At("foldr_3", 6, 1857),
        At("foldr_4", 7, 1872),
        At("foldr_5", 8, 1877),
        At("foldr_6", 6, 1883)
    );
}
