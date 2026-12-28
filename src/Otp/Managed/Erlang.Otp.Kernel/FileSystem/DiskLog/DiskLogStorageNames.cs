// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class DiskLogStorageNames
{
    internal const string Module = DiskLogStorageLibraryNames.Module;
    internal const string Source = "disk_log_1.erl";
    internal const string IntOpen = "int_open";
    internal const string ExtOpen = "ext_open";
    internal const string Logl = "logl";
    internal const string Close = "close";
    internal const string Truncate = "truncate";
    internal const string Chunk = "chunk";
    internal const string Sync = "sync";
    internal const string WriteCache = "write_cache";
    internal const string MfIntOpen = "mf_int_open";
    internal const string MfIntLog = "mf_int_log";
    internal const string MfIntClose = "mf_int_close";
    internal const string MfIntInc = "mf_int_inc";
    internal const string MfExtInc = "mf_ext_inc";
    internal const string MfIntChunk = "mf_int_chunk";
    internal const string MfIntChunkStep = "mf_int_chunk_step";
    internal const string MfSync = "mf_sync";
    internal const string MfWriteCache = "mf_write_cache";
    internal const string MfExtOpen = "mf_ext_open";
    internal const string MfExtLog = "mf_ext_log";
    internal const string MfExtClose = "mf_ext_close";
    internal const string OpenRotateLogFile = "open_rotate_log_file";
    internal const string DoRotate = "do_rotate";
    internal const string RotateExtLog = "rotate_ext_log";
    internal const string RotateWriteCache = "rotate_write_cache";
    internal const string RotateExtClose = "rotate_ext_close";
    internal const string ChangeSizeRotate = "change_size_rotate";
    internal const string GetRotateSize = "get_rotate_size";
    internal const string RotateFiles = "rotate_files";
    internal const string PrintIndexFile = "print_index_file";
    internal const string ReadIndexFile = "read_index_file";
    internal const string ReadSizeFile = "read_size_file";
    internal const string ReadSizeFileVersion = "read_size_file_version";
    internal const string ChunkReadOnly = "chunk_read_only";
    internal const string MfIntChunkReadOnly = "mf_int_chunk_read_only";
    internal const string ChangeSizeWrap = "change_size_wrap";
    internal const string GetWrapSize = "get_wrap_size";
    internal const string IsHead = "is_head";
    internal const string Position = "position";
    internal const string TruncateAt = "truncate_at";
    internal const string Fwrite = "fwrite";
    internal const string Fclose = "fclose";
    internal const string SetQuiet = "set_quiet";
    internal const string IsQuiet = "is_quiet";
    internal const string RemoveFiles = "remove_files";

    internal static readonly (string Name, int Arity, int Line)[] Exports =
    [
        (IntOpen, 4, 334),
        (ExtOpen, 4, 430),
        (Logl, 1, 91),
        (Close, 3, 312),
        (Truncate, 3, 119),
        (Chunk, 5, 137),
        (Sync, 2, 115),
        (WriteCache, 2, 110),
        (MfIntOpen, 7, 661),
        (MfIntLog, 3, 717),
        (MfIntClose, 2, 865),
        (MfIntInc, 2, 692),
        (MfExtInc, 2, 894),
        (MfIntChunk, 4, 775),
        (MfIntChunkStep, 3, 836),
        (MfSync, 1, 857),
        (MfWriteCache, 1, 850),
        (MfExtOpen, 7, 872),
        (MfExtLog, 3, 920),
        (MfExtClose, 2, 978),
        (OpenRotateLogFile, 3, 1012),
        (DoRotate, 2, 1068),
        (RotateExtLog, 3, 1121),
        (RotateWriteCache, 1, 1148),
        (RotateExtClose, 1, 1154),
        (ChangeSizeRotate, 2, 999),
        (GetRotateSize, 1, 1615),
        (RotateFiles, 2, 1077),
        (PrintIndexFile, 1, 1396),
        (ReadIndexFile, 1, 1248),
        (ReadSizeFile, 1, 1448),
        (ReadSizeFileVersion, 1, 1453),
        (ChunkReadOnly, 5, 224),
        (MfIntChunkReadOnly, 4, 806),
        (ChangeSizeWrap, 3, 985),
        (GetWrapSize, 1, 1612),
        (IsHead, 1, 622),
        (Position, 3, 1688),
        (TruncateAt, 3, 1722),
        (Fwrite, 4, 1641),
        (Fclose, 2, 1766),
        (SetQuiet, 1, 1771),
        (IsQuiet, 0, 1774),
        (RemoveFiles, 4, 1591)
    ];

    internal const string ReadOnly = "read_only";
    internal const string Cache = "cache";
    internal const string Continuation = "continuation";
    internal const string Handle = "handle";
    internal const string Rotation = "rotate_handle";
    internal const string Wrap = "wrap";
    internal const string Rotate = "rotate";
    internal const string Yes = "yes";
    internal const string YesOpen = "yes_not_closed";
    internal const string No = "no";
    internal const string False = "false";
    internal const string None = "none";
    internal const string Repaired = "repaired";
    internal const string Existed = "existed";
    internal const string New = "new";
    internal const string Begin = "bof";
    internal const string Current = "cur";
    internal const string Quiet = "quiet";
    internal const string Timer = "write_cache_timer_is_running";
    internal const string Undefined = "undefined";
    internal const string Append = "append";
    internal const string End = "end_of_log";
    internal const string NeedRepair = "need_repair";
    internal const string NotLog = "not_a_log_file";
    internal const string FileError = "file_error";
    internal const string InvalidHeader = "invalid_header";
    internal const string InvalidIndex = "invalid_index_file";
    internal const string Corrupt = "corrupt_log_file";
    internal const string CouldNotReopen = "could_not_reopen_file";
    internal const string CouldNotCreate = "could_not_create_dir_for_file";
    internal const string NoEntry = "enoent";
    internal const string SendAfter = "send_after";
    internal const string Apply = "apply";
    internal const string Serialize = "term_to_binary";
    internal const string Deserialize = "binary_to_term";
    internal const string ListToBinary = "list_to_binary";
    internal const string Checksum = "md5";
    internal const string Exit = "EXIT";
    internal const string Concat = "concat";
    internal const string EnsureDirectory = "ensure_dir";
    internal const string ReadInfo = "read_file_info";
    internal const string Index = "idx";
    internal const string Size = "siz";
    internal const string Temporary = "TMP";
    internal const string Dot = ".";
    internal const string Archive = ".gz";
    internal const string Default = "default";
    internal const string Deflated = "deflated";
    internal const string Finish = "finish";
    internal const string DeflateInit = "deflateInit";
    internal const string DeflateEnd = "deflateEnd";
    internal const string Deflate = "deflate";
    internal const string InfoMessage = "info_msg";
    internal const string Format = "format";
    internal const string IndexBegin = "-- Index begin --~n";
    internal const string IndexCurrent = "cur file: ~w~n";
    internal const string IndexEntry = " ~p  items: ~w~n";
    internal const string IndexEnd = "-- end --~n";
    internal const string Repairing = "disk_log: repairing ~tp ...\n";
    internal const string Missing = "disk_log: chunk error. File ~tp missing.\n\n";
}
