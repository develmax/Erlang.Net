using static Erlang.ArrayFrames;
using static Erlang.ArrayNames;

namespace Erlang;

internal sealed record ArrayMapFrames(
    CollectionFrame BadArray,
    CollectionFrame BadRange,
    CollectionFrame Range,
    CollectionFrame Single,
    CollectionFrame Many,
    CollectionFrame First,
    CollectionFrame Middle,
    CollectionFrame Last,
    CollectionFrame Callback
)
{
    internal static readonly ArrayMapFrames Left = new(
        At(MapFoldLeft, 3, 1994),
        At(MapFoldLeft, 5, 2026),
        At(MapFoldLeft, 5, 2019),
        At("mapfoldl_1", 8, 2038),
        At("mapfoldl_1", 8, 2042),
        At("mapfoldl_2", 12, 2049),
        At("mapfoldl_2_1", 10, 2053),
        At("mapfoldl_2_1", 10, 2056),
        At("mapfoldl_3_1", 7, 2065)
    );

    internal static readonly ArrayMapFrames Right = new(
        At(MapFoldRight, 3, 2186),
        At(MapFoldRight, 5, 2217),
        At(MapFoldRight, 5, 2210),
        At("mapfoldr_1", 8, 2229),
        At("mapfoldr_1", 8, 2233),
        At("mapfoldr_2", 12, 2240),
        At("mapfoldr_2_1", 10, 2244),
        At("mapfoldr_2_1", 10, 2247),
        At("mapfoldr_3_1", 7, 2256)
    );

    internal static readonly ArrayMapFrames SparseLeft = new(
        At(SparseMapFoldLeft, 3, 2091),
        At(SparseMapFoldLeft, 5, 2119),
        At(SparseMapFoldLeft, 5, 2112),
        At("sparse_mapfoldl_1", 8, 2131),
        At("sparse_mapfoldl_1", 8, 2135),
        At("sparse_mapfoldl_2", 12, 2142),
        At("sparse_mapfoldl_2_1", 10, 2146),
        At("sparse_mapfoldl_2_1", 10, 2149),
        At("sparse_mapfoldl_3_1", 8, 2161)
    );

    internal static readonly ArrayMapFrames SparseRight = new(
        At(SparseMapFoldRight, 3, 2276),
        At(SparseMapFoldRight, 5, 2304),
        At(SparseMapFoldRight, 5, 2297),
        At("sparse_mapfoldr_1", 8, 2316),
        At("sparse_mapfoldr_1", 8, 2320),
        At("sparse_mapfoldr_2", 12, 2327),
        At("sparse_mapfoldr_2_1", 10, 2331),
        At("sparse_mapfoldr_2_1", 10, 2334),
        At("sparse_mapfoldr_3_1", 8, 2346)
    );
}
