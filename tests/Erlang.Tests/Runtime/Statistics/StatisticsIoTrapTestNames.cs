namespace Erlang.Tests;

internal static class StatisticsIoTrapTestNames
{
    private const string Prefix = "runtime/statistics-io-trap/";
    internal const string Managed = Prefix + "managed-scheduler-byte-ownership-and-receive-traces";
    internal const string Mixed = Prefix + "mixed-scheduler-byte-ownership-and-receive-traces";
    internal const string Foreign = Prefix + "foreign-four-tuple-and-offline-worker";
    internal const string Cancellation = Prefix + "requester-exit-joins-held-worker";
    internal const string Failure = "Statistics IO trap invariant failed";
    internal const int Workers = 2;
    internal const int First = 1;
    internal const int Second = 2;
    internal const int TraceFields = 4;
    internal const int ReplyFields = 4;
    internal const int ForeignCount = 100;
    internal static ReadOnlySpan<byte> Open => [RamFileDriverProtocol.Open, 0, 0, 0, RamFileDriverProtocol.ReadMode | RamFileDriverProtocol.WriteMode, 42, 36, 98];
    internal static ReadOnlySpan<byte> Read => [RamFileDriverProtocol.Read, 0, 0, 0, 3];
}
