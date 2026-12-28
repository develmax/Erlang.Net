namespace Erlang.Tests;

internal static class EtsTraversalOrderNames
{
    internal const string Test = "runtime/ets-select-hash-chains-and-graph-traversal";
    internal const string Resource = "ets_traversal_order.etf";
    internal const string Digest = "4CFE3A0AC89BECA6438FF2790BE7C7360B6C1D30EEBC6960BDA0CB16DCF7E213";
    internal const string Runtime = "erlang";
    internal const string Module = "ets";
    internal const string Table = "traversal";
    internal const string New = "new";
    internal const string Insert = "insert";
    internal const string Delete = "delete";
    internal const string Batch = "batch";
    internal const string Normal = "normal";
    internal const int TableCount = 24;
    internal const int ObservationCount = 328;
    internal const string Failure = "ETS traversal observation differs from OTP 29.2.1";
}
