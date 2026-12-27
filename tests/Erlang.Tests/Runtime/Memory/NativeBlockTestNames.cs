namespace Erlang.Tests;

internal static class NativeBlockTestNames
{
    internal const string RealArrays = "runtime/allocator-control/shared-atomic-and-counter-carriers-with-live-reconfiguration";
    internal const string Persistent = "runtime/allocator-control/shared-pairs-tables-snapshot-and-retirement";
    internal const string Parallel = "runtime/allocator-control/concurrent-retirement-reuse-and-owner-isolation";
    internal const string AtomicsOwner = "AtomicsOwner413";
    internal const string CountersOwner = "CountersOwner421";
    internal const string Allocate = "Create";
    internal const string Retire = "Retire";
    internal const string Enter = "Enter";
    internal const string Carrier = "Carrier434";
    internal const string AllocatedBytes = "AllocatedBytes";
    internal const string Capacity = "Capacity";
    internal const string Memory = "memory";
    internal const string StandardBlocks = "StandardBlocks";
    internal const string LiteralBlocks = "LiteralBlocks";
    internal const string LongLivedBlocks = "LongLivedBlocks";
    internal const string Live = "LiveCarriers";
    internal const string PersistentTerms = "PersistentTerms";
    internal const string Arena = "arena";
    internal const string AcquireSnapshot = "AcquireSnapshot";
    internal const string Put = "Put";
    internal const string Erase = "Erase";
    internal const string Get = "Get";
    internal const int Threshold = 256000;
    internal const ulong Cells = 1024;
    internal const int CounterLanes = 2;
    internal const int Workers = 4;
    internal const int Iterations = 128;
    internal const int InitialKey = 401;
    internal const int Marker = 9421;
}
