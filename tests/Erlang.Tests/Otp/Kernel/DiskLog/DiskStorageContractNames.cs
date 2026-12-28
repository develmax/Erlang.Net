namespace Erlang.Tests;

internal static class DiskStorageContractNames
{
    internal const string Module = "disk_log_1";
    internal const string FileApi = "file";
    internal const string Inspection = "check";
    internal const string ReadFile = "read_file";
    internal const string WriteFile = "write_file";
    internal const string Cwd = "set_cwd";
    internal const string Failure = "OTP disk_log_1 comparison failed";
    internal const string Root = "erl-disk-storage-";
    internal const string Source = "disk_storage_contract.etf";
    internal const string Digest = "B1B69048D7A153787A26C7342783BD02F35F0F98330B01EFCE9F38F9F16F0695";
    internal const string Image = "Erlang.Tests.LocalFiles.disk_log_1.beam";
    internal const string ImageDigest = "C754BD0D226B40A290090F32F3D5958904140F3724F82D5554FFC02C909B0833";
    internal const string Io = "io";
    internal const string ExtOpen = "ext_open";
    internal const string Truncate = "truncate";
    internal const string ReadWrite = "read_write";
    internal const string FileError = "file_error";
    internal const string Denied = "eacces";
    internal const string Error = "error";
    internal const string DeniedFile = "forbidden.log";
    internal const string TornFile = "truncated.log";
    internal const string IntOpen = "int_open";
    internal const string ReadOnly = "read_only";
    internal const string ReadChunk = "chunk_read_only";
    internal const string Close = "close";
    internal const string False = "false";
    internal const string ModuleInfo = "module_info";
    internal const string Ok = "ok";
    internal const string PidOwner = "owner";
    internal const string Handle = "handle";
    internal const string Ahead = "r_ahead_size";
    internal const string BufferKey = "r_buffer";
    internal const string Descriptor = "file_descriptor";
    internal const string Raw = "prim_file";
    internal const string Owned = "owned";
    internal const string OwnedWrite = "owned_write";
    internal const string Continuation = "continuation";
    internal const string Keep = "keep";
    internal const string Stored = "stored";
    internal const string Previous = "prev";
    internal const string State = "state";
    internal const string TimerCheck = "timer";
    internal const string TimerFlag = "write_cache_timer_is_running";
    internal const string Flush = "write_cache";
    internal const string Dictionary = "dictionary";
    internal const string Undefined = "undefined";
    internal const string Returned = "returned";
    internal const string None = "none";
    internal const string Repeat = "repeat";
    internal const string Done = "finished";
    internal const string Request = "io_request";
    internal const string Reply = "io_reply";
    internal const string Put = "put_chars";
    internal const string Unicode = "unicode";
    internal const string Library = "io_lib";
    internal const string Format = "format";
    internal const string Normal = "normal";
    internal const string Zip = "zip";
    internal const string Selection = "otp/disk-log-storage-selection";
    internal const string Managed = "otp/disk-log-storage-managed";
    internal const string Linked = "otp/disk-log-storage-linked";
    internal const int Exports = 44;
    internal const int Observations = 271;
    internal const int Events = 34;
    internal const int MaximumRepeat = 100100;
    internal const int Deadline = 10;
    internal static readonly string[] Dependencies = ["erlang", "file", "error_logger", "lists", "filelib", "zlib", "io"];
    internal static readonly string[] Groups =
    [
        "headers", "versions", "internal", "external", "repair", "chunks", "large", "timer", "wrap_int", "wrap_ext", "rotation"
    ];
    internal static readonly int[] Counts = [23, 48, 33, 20, 15, 32, 12, 14, 27, 21, 26];
}
