namespace Erlang.Tests;

internal static class MapToListNames
{
    internal const string Empty = "runtime/maps-to-list/empty-map-and-exhausted-iterator";
    internal const string Exact = "runtime/maps-to-list/exact-numeric-keys";
    internal const string Ordered = "runtime/maps-to-list/ordered-and-repeated-keys";
    internal const string Large = "runtime/maps-to-list/large-map-and-cursor";
    internal const string Invalid = "runtime/maps-to-list/badmap-carries-argument-and-location";
    internal const string Broken = "runtime/maps-to-list/bad-continuation-preserves-original-source";
    internal const string Failure = "Unexpected maps:to_list/1 result or stack.";
    internal const string Module = "maps";
    internal const string ToList = "to_list";
    internal const string End = "none";
    internal const string Bad = "broken";
    internal const string Source = "maps.erl";
    internal const string File = "file";
    internal const string Line = "line";
    internal const string ErrorInfo = "error_info";
    internal const string FormatterModule = "module";
    internal const string Formatter = "erl_stdlib_errors";
    internal const int ErrorLine = 1303;
    internal const int LargeSize = 257;
}
