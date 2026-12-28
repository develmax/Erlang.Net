namespace Erlang.Tests;

internal static class AllocatorControlTestNames
{
    internal const string Test = "runtime/allocator-control/typed-request-and-backend-capability";
    internal const string Accepted = "ok";
    internal const string Unknown = "other";
    internal const string Aligned = "sys_aligned_alloc";
    internal const string Failed = "Unexpected system_flag(erts_alloc, Request) response.";
    internal const int UpperUnsupportedThreshold = 3999;
    internal const int MinimumThreshold = 4000;
    internal const int SampleLength = 8192;
    internal const int SampleTerms = 128;
    internal const string CarrierBytes = "CarrierBytes";
    internal const string Carriers = "runtime/allocator-control/ets-threshold-batch-storage-and-independent-retirement";
    internal const int TuningRequest = 256000;
}
