namespace Erlang.Tests;

internal static class IntegerPairNames
{
    internal const string Physical = "runtime/beam/integer-pair-both-orders-and-independent-controls";
    internal const string Boundaries = "runtime/beam/integer-pair-errors-floats-and-portable-overrides";
    internal const string Observers = "runtime/beam/integer-pair-instruction-gc-last-calls-and-function-trace";
    internal const string First = "first";
    internal const string Last = "last";
    internal const string Repeat = "repeat";
    internal const string Separate = "separate";
    internal const string Combine = "combine";
    internal const string Operation = "gc_bif2";
    internal const string Failure = "Unexpected integer pair dispatch, result or lifetime.";
    internal const string NonNumeric = "not_numeric";
    internal const int Slots = 16;
    internal static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(2);
    internal const int ProductWords = 4;
    internal const string Module = "integer_pair";
    internal const string Source = ".integer_pair.erl";
    internal const string Image = ".integer_pair.beam";
    internal const string SourceDigest = "2046C0A3D9882D7EE11C0929300D1B4BFD007222E18215E185723F835D042A4D";
    internal const string ImageDigest = "D185C468D0C0BB04C28CBEA6ED01ADCF7F7498CC5BC1EB0A4159FDA41F39D52F";

    // SHA-256 of the complete uncompressed ETF returned at both +S 1:1 and +S 2:2.
    internal static readonly (string Name, string Digest)[] Profiles =
    [
        (First, "F44E30693EFDD9E815C5A8894BDDC1D552852C90C1F8F6F5A3792FD4EFDD4762"),
        (Last, "F44E30693EFDD9E815C5A8894BDDC1D552852C90C1F8F6F5A3792FD4EFDD4762"),
        (Repeat, "052F9B50672EB524BD20502F2579AE940F4DBBD694DC6E1B358FE92DE90137D1"),
        (Separate, "F15D0EBF7B5784A940D08A3CDB15E5C1315B0AB8075337220ADDA0C1980A3173")
    ];
}
