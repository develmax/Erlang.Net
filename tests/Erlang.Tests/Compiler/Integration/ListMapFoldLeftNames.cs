namespace Erlang.Tests;

internal static class ListMapFoldLeftNames
{
    internal const string Empty = "runtime/lists/mapfoldl-empty-and-guard";
    internal const string Order = "runtime/lists/mapfoldl-left-to-right-accumulator";
    internal const string Callback = "runtime/lists/mapfoldl-callback-fails-before-tail";
    internal const string Pair = "runtime/lists/mapfoldl-pair-before-improper-tail";
    internal const string Improper = "runtime/lists/mapfoldl-current-accumulator-in-clause";
    internal const string Deep = "runtime/lists/mapfoldl-repeated-yields";
    internal const string Boundaries = "runtime/lists/sublist-negative-and-unbounded-lengths";
    internal const string RangeCase = "runtime/lists/sublist-start-position-precedes-length";
    internal const string ReachedTail = "runtime/lists/sublist-helper-arguments-and-truncated-tail";
    internal const string LongPrefix = "runtime/lists/sublist-long-iterative-prefix";
    internal const string Module = "lists";
    internal const string Function = "mapfoldl";
    internal const string Helper = "mapfoldl_1";
    internal const string Sublist = "sublist";
    internal const string SublistHelper = "sublist_2";
    internal const string Extension = ".erl";
    internal const string Initial = "seed";
    internal const string Marker = "bad_tail";
    internal const string Failure = "Unexpected list traversal behavior.";
    internal const int Iterations = 4096;
    internal const int Width = 130;
    internal const int MapEntry = 2669;
    internal const int MapHelper = 2672;
    internal const int MapTransform = 2673;
    internal const int MapContinue = 2674;
    internal const int RangeLine = 668;
    internal const int TakeLine = 697;
    internal const int SublistLine = 700;
    internal const int SublistContinue = 701;
}
