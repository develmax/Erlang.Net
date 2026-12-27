namespace Erlang.Tests;

internal static class ManagedArrayTestNames
{
    internal const string Shape = "runtime/managed-array/cache-shape-and-pruning";
    internal const string Callbacks = "runtime/managed-array/sparse-traversal-and-callback-errors";
    internal const string Concurrent = "runtime/managed-array/concurrent-immutable-cache";
    internal const string Failure = "Managed array contract failed.";
    internal const int Exports = 50;
    internal const int Workers = 4;
    internal const int LargeIndexBits = 75;
}
