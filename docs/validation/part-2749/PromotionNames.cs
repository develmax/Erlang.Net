using Erlang;

internal static class PromotionNames
{
    internal const string Image = "tuple_promotion.beam";
    internal const string Module = "tuple_promotion";
    internal const string ProcessInfo = "process_info";
    internal const string RuntimeModule = "erlang";
    internal const string ReceiveTimeout = "message";
    internal const string Status = "status";
    internal const string Heap = "heap_size";
    internal const string Total = "total_heap_size";
    internal const string Stack = "stack_size";
    internal const string GarbageCollectionInfo = "garbage_collection_info";
    internal const string Missing = "undefined";
    internal const string Waiting = "waiting";
    internal const string OldCapacity = "old_heap_block_size";
    internal const string OldSize = "old_heap_size";
    internal const string FragmentSize = "mbuf_size";
    internal const string Samples = "tuple_promotion.etf";
    internal const string Spawn = "spawn_opt";
    internal const string Down = "DOWN";
    internal const string ProcessKind = "process";
    internal const string Ready = "ready";
    internal const string Resume = "check";
    internal const string Done = "done";
    internal const string AfterReady = "after_ready";
    internal const string Normal = "normal";
    internal const string SampleFailure = "missing sample before done";
    internal const string Kill = "kill";
    internal const string Limit = "size";
    internal const string ErrorLogger = "error_logger";
    internal const string OldHeap = "old_heap";
    internal const string WaitTimeout = "No waiting worker";
    internal const string MissingWorker = "The worker never entered its allocation probe";

    internal static Exception ProtocolFailure(Term received) =>
        new InvalidDataException($"Unexpected worker message {received}");

    internal static Exception BadExit(Term reason) =>
        new InvalidOperationException($"Unexpected termination {reason}");
}
