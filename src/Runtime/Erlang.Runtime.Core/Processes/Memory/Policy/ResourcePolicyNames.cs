namespace Erlang;

internal static class ResourcePolicyNames
{
    internal const string PilotRequired = "Owned collection requires the internal rooted payload profile.";
    internal const string MinimumHeap = "min_heap_size";
    internal const string MinimumBinaryHeap = "min_bin_vheap_size";
    internal const string FullSweepAfter = "fullsweep_after";
    internal const string WordWidthRequired = "The pinned heap-size policy supports 32-bit or 64-bit words.";
    internal const string NoHeapSize = "No representable pinned OTP heap-size class exists for this request.";
    internal const ulong InitialHeapWords = 233;
    internal const ulong InitialBinaryHeapWords = 46422;
    internal const string MinorCollections = "minor_gcs";
    internal const int FirstHeapClass = 12;
    internal const int SecondHeapClass = 38;
    internal const int FibonacciClassCount = 23;
    internal const int GrowthDivisor = 5;
    internal const int TableLength64 = 154;
    internal const int TableLength32 = 59;
    internal const int SmallTagBits = 4;
    internal const int SignedValueBit = 1;
    internal const int MaximumByteAddressBits64 = 53;
}
