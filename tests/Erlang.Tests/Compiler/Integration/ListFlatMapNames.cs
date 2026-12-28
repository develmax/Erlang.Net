namespace Erlang.Tests;

internal static class ListFlatMapNames
{
    internal const string Empty = "runtime/lists/flatmap-empty-and-guard";
    internal const string Branches = "runtime/lists/flatmap-three-continuation-branches";
    internal const string Callback = "runtime/lists/flatmap-callback-fails-before-append";
    internal const string Improper = "runtime/lists/flatmap-improper-tail-before-append";
    internal const string Append = "runtime/lists/flatmap-append-sees-rest";
    internal const string Deep = "runtime/lists/flatmap-iterative-many-callback-results";
    internal const string Module = "lists";
    internal const string Function = "flatmap";
    internal const string Helper = "flatmap_1";
    internal const string Invalid = "invalid_prefix";
    internal const string Marker = "bad_tail";
    internal const string Erlang = "erlang";
    internal const string Failure = "Unexpected lists flatmap behavior.";
    internal const int Iterations = 4096;
}
