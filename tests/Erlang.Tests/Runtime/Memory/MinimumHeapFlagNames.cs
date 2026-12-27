namespace Erlang.Tests;

internal static class MinimumHeapFlagNames
{
    internal const string LogicalCase = "runtime/process-flag/heap-minima-vm-floor-errors-and-snapshot";
    internal const string PhysicalCase = "runtime/process-flag/heap-minima-destination-and-binary-sweeps";
    internal const string LimitCase = "runtime/process-flag/heap-minima-source-and-destination-peak";
    internal const string ConcurrentCase = "runtime/process-flag/heap-minima-concurrent-consistent-read";
    internal const string Module = "erlang";
    internal const string ProcessFlag = "process_flag";
    internal const string SystemFlag = "system_flag";
    internal const string ProcessInfo = "process_info";
    internal const string MinHeap = "min_heap_size";
    internal const string MinBinary = "min_bin_vheap_size";
    internal const string MaxHeap = "max_heap_size";
    internal const string HeapSize = "heap_size";
    internal const string Gc = "garbage_collect";
    internal const string Policy = "garbage_collection";
    internal const string Details = "garbage_collection_info";
    internal const string YoungBinary = "bin_vheap_block_size";
    internal const string OldBinary = "bin_old_vheap_block_size";
    internal const string YoungPressure = "bin_vheap_size";
    internal const string OldPressure = "bin_old_vheap_size";
    internal const string BadArgument = "badarg";
    internal const string Put = "put";
    internal const string Get = "get";
    internal const string Erase = "erase";
    internal const string Payload = "payload";
    internal const string Kind = "type";
    internal const string Minor = "minor";
    internal const string Size = "size";
    internal const string Logger = "error_logger";
    internal const string Disabled = "false";
    internal const string Killed = "killed";
    internal const string Normal = "normal";
    internal const string Capacity = "YoungCapacityWords";
    internal const string Failure = "Minimum heap flag, live block size or binary sweep mismatch.";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
}
