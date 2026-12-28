namespace Erlang.Tests;

internal static class ProcLibHibernateLimitNames
{
    internal const string Test = "runtime/proc-lib-hibernate-bounded-sweep-then-resume-budget";
    internal const string SafetyTest = "runtime/hibernate-relocation-preserves-or-rejects-live-roots";
    internal const string AdmissionTest = "runtime/proc-lib-hibernate-resume-reuses-owned-x-arguments";
    internal const string WarningTest = "runtime/proc-lib-hibernate-warning-relocation-and-release";
    internal const string BinaryTest = "runtime/proc-lib-hibernate-readonly-binary-limits-logger-and-retirement";
    internal const string Offheap = "magicReferences576";
    internal const string SystemFlag = "system_flag";
    internal const string SystemLogger = "system_logger";
    internal const string Log = "log";
    internal const string Error = "error";
    internal const string Threshold = "fullsweep_after";
    internal const string Exit = "exit";
    internal const string ExplicitWarning = "ExplicitHeapWarning";
    internal const string OldHeapBlock = "old_heap_block_size";
    internal const string GuestName = "proc_lib_owned_wake";
    internal const string GuestFile = "proc_lib_owned_wake.erl";
    internal const string RuntimeGate = "gate";
    internal const string Processes = "processes";
    internal const string OldBlocks = "oldBlocks508";
    internal const string Promotion = "promotionSpace";
    internal const string Metadata = "SourceLocationMetadata";
    internal const string GuestSource = """
        -module(proc_lib_owned_wake).
        -export([init/1,wake/1]).

        init(P) ->
            P ! ready,
            receive start -> proc_lib:hibernate(proc_lib_owned_wake,wake,[P]) end.

        wake(P) ->
            P ! awake,
            receive wake -> ok end,
            receive release -> ok end.
        """;
    internal const string Failure = "Invalid bounded hibernation or resumed collection.";
    internal const string Worker = "proc_lib_hibernate_budget";
    internal const string Statistics = "statistics";
    internal const string Maximum = "max_heap_size";
    internal const string Minimum = "min_heap_size";
    internal const string Size = "size";
    internal const string Logger = "error_logger";
    internal const string Shared = "include_shared_binaries";
    internal const string False = "false";
    internal const string HeapType = "Erlang.ProcessTermHeap";
    internal const string Initial = "EnsureInitialCapacity";
    internal const string ReleaseCell = "Release";
    internal const string Slabs = "slabs";
    internal const string Slab = "Slab";
    internal const string Cells = "Cells";
    internal const string FreeWords = "FreeWords";
    internal const string Length = "Length";
    internal const string Roots = "RootedTerms526";
    internal const string Headers = "RawHeaders526";
    internal const string Numeric = "RawNumericWords556";
    internal const string Disposed = "Disposed526";
    internal const string Storage = "Storage";
    internal const string Offset = "AllocationOffset526";
    internal const string Collect = "CollectArena";
    internal const string Begin = "BeginHibernate";
    internal const string End = "EndHibernate";
    internal const string Borrow = "Borrow";
    internal const string Value = "Value";
    internal const string Pin = "PinAddress";
    internal const string Capture = "CaptureRawAddress571";
    internal const string Raw = "ReadRawAddress571";
    internal const string Retire = "RetireAsync";
    internal const string Shift = "shift";
    internal const string PinnedHeader = "pinned_header";
    internal const string Header = "header";
    internal const string Number = "number";
}
