namespace Erlang.Tests;

internal static class StatisticsProtocolTestNames
{
    private const string Prefix = "runtime/statistics-protocol/";
    internal const string Routes = Prefix + "managed-only-all-selectors-online-and-offline";
    internal const string Invalid = Prefix + "unknown-atoms-and-non-atom-error-stacks";
    internal const string Signals = Prefix + "microstate-reset-does-not-leak-acknowledgements";
    internal const string Counts = Prefix + "ram-port-garbage-collection-and-vm-isolation";
    internal const string Failure = "Statistics protocol invariant failed";
    internal const string Unknown = "run_queues_all";
    internal const string Marker = "unrelated";
    internal const int Normal = 2;
    internal const int DirtyCpu = 2;
    internal const int DirtyIo = 2;
    internal const int Samples = 20;
    internal const int Repetitions = 8;
    internal const int SingleQueue = 1;
    internal const int BothQueues = 2;
    internal const int WorkerMapSize = 3;
    internal static ReadOnlySpan<byte> Payload => [42, 36, 98];
}
