// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;

namespace Erlang;

internal static class DiskLogServiceNames
{
    internal const string Sup = DiskLogServiceLibraryNames.Supervisor;
    internal const string All = "all";
    internal const string Internal = "internal";
    internal const string External = "external";
    internal const string Arg = "arg";
    internal const string Name = "name";
    internal const string Size = "size";
    internal const string Mode = "mode";
    internal const string LinkTo = "linkto";
    internal const string Repair = "repair";
    internal const string Notify = "notify";
    internal const string Type = "type";
    internal const string Head = "head";
    internal const string HeadFunction = "head_func";
    internal const string Halt = "halt";
    internal const string HaltInternal = "halt_int";
    internal const string HaltExternal = "halt_ext";
    internal const string WrapInternal = "wrap_int";
    internal const string WrapExternal = "wrap_ext";
    internal const string RotateExternal = "rotate_ext";
    internal const string NameSuffix = ".LOG";
    internal const string Log = "log";
    internal const string BinaryLog = "blog";
    internal const string LogTerms = "log_terms";
    internal const string BinaryTerms = "blog_terms";
    internal const string Async = "alog";
    internal const string AsyncTerms = "alog_terms";
    internal const string AsyncBinary = "balog";
    internal const string AsyncBinaryTerms = "balog_terms";
    internal const string InternalOpen = "internal_open";
    internal const string StartChild = "start_child";
    internal const string StartLog = "istart_link";
    internal const string Init = "init";
    internal const string CloseFiles = "ll_close";
    internal const string OpenFiles = "ll_open";
    internal const string DoLog = "do_log";
    internal const string DoInfo = "do_info";
    internal const string DoSync = "do_sync";
    internal const string PidName = "pid2name";
    internal const string Pids = "disk_log_pids";
    internal const string BinaryTruncate = "btruncate";
    internal const string Reopen = "reopen";
    internal const string BinaryReopen = "breopen";
    internal const string NextFile = "next_file";
    internal const string Increment = "inc_wrap_file";
    internal const string ChangeSize = "change_size";
    internal const string ChangeNotify = "change_notify";
    internal const string ChangeHeader = "change_header";
    internal const string Block = "block";
    internal const string Unblock = "unblock";
    internal const string FormatError = "format_error";
    internal const string Continue = "system_continue";
    internal const string TerminateSystem = "system_terminate";
    internal const string ChangeSystem = "system_code_change";
    internal const string HandleCall = "handle_call";
    internal const string HandleCast = "handle_cast";
    internal const string HandleInfo = "handle_info";
    internal const string Terminate = "terminate";
    internal const string CodeChange = "code_change";
    internal const string State = "state";
    internal const string Pending = "pending";
    internal const string PendingReply = "pending_reply";
    internal const string Reply = "reply";
    internal const string NoReply = "noreply";
    internal const string Local = "local";
    internal const string Worker = "worker";
    internal const string Supervisor = "supervisor";
    internal const string Permanent = "permanent";
    internal const string SafeSupervisor = "kernel_safe_sup";
    internal const string AlreadyStarted = "already_started";
    internal const string Named = "named_table";
    internal const string Set = "set";
    internal const string AllKeys = "$1";
    internal const string Any = "_";
    internal const string Match = "match";
    internal const string Sort = "sort";
    internal const string Search = "keysearch";
    internal const string Replace = "keyreplace";
    internal const string Remove = "keydelete";
    internal const string Add = "++";
    internal const string Reverse = "reverse";
    internal const string Length = "length";
    internal const string ByteSize = "byte_size";
    internal const string Link = "link";
    internal const string Unlink = "unlink";
    internal const string Spawn = "spawn";
    internal const string SpawnLink = "spawn_link";
    internal const string OpenWorker = "-do_internal_open/6-fun-0-";
    internal const string Flag = "process_flag";
    internal const string TrapExit = "trap_exit";
    internal const string Where = "whereis";
    internal const string Put = "put";
    internal const string Get = "get";
    internal const string Erase = "erase";
    internal const string Recovered = "recovered";
    internal const string BadBytes = "badbytes";
    internal const string SizeMismatch = "size_mismatch";
    internal const string Mismatch = "arg_mismatch";
    internal const string NameOpen = "name_already_open";
    internal const string RepairReadOnly = "repair_read_only";
    internal const string OpenReadOnly = "open_read_only";
    internal const string OpenReadWrite = "open_read_write";
    internal const string ReadOnly = "read_only_mode";
    internal const string FormatExternal = "format_external";
    internal const string BlockedLog = "blocked_log";
    internal const string Full = "full";
    internal const string NotBlocked = "not_blocked";
    internal const string NotBlockedBy = "not_blocked_by_pid";
    internal const string NotOwner = "not_owner";
    internal const string TooSmall = "new_size_too_small";
    internal const string HaltLog = "halt_log";
    internal const string RotateLog = "rotate_log";
    internal const string SameFile = "same_file_name";
    internal const string NotWrap = "not_internal_wrap";
    internal const string NoNode = "nonode";
    internal const string NodeDown = "nodedown";
    internal const string Closed = "closed";
    internal const string IsFull = "is_full";
    internal const string Items = "items";
    internal const string Users = "users";
    internal const string Owners = "owners";
    internal const string Status = "status";
    internal const string CurrentBytes = "no_current_bytes";
    internal const string CurrentItems = "no_current_items";
    internal const string TotalItems = "no_items";
    internal const string Written = "no_written_items";
    internal const string CurrentFile = "current_file";
    internal const string Overflows = "no_overflows";
    internal const string Blocked = "blocked";
    internal const string Truncated = "truncated";
    internal const string Big = "big";
    internal const string Failed = "failed";
    internal const string ErrorStatus = "error_status";
    internal const string System = "system";
    internal const string HandleSystem = "handle_system_msg";
    internal const string TermsToBins = "terms2bins";
    internal const string BinaryList = "make_binary_list";

    internal const int SupervisorShutdown = 1000;
    internal const int ServerShutdown = 2000;
    internal const int GroupLimit = 64 * 1024;
    internal const int PendingName = 2;
    internal const int PendingPid = 3;
    internal const int OwnerPid = 1;
    internal const int WorkerIndex = 0;
    internal const int TermsToBinsLine = 2040;
    internal const int BinaryListLine = 2055;

    internal static readonly (string Function, int Arity, int Line)[] ServerCalls =
    [
        (F.StartLink, 0, 48),
        (F.Start, 0, 51),
        (F.Open, 1, 54),
        (F.Close, 1, 60),
        (All, 0, 66),
        (Init, 1, 74),
        (HandleCall, 3, 80),
        (HandleInfo, 2, 86),
        (HandleCast, 2, 126),
        (CodeChange, 3, 130),
        (Terminate, 2, 133)
    ];

    internal static readonly (string Function, int Arity, int Line)[] LogCalls =
    [
        (F.Open, 1, 412),
        (Log, 2, 436),
        (BinaryLog, 2, 448),
        (LogTerms, 2, 465),
        (BinaryTerms, 2, 479),
        (Async, 2, 497),
        (AsyncTerms, 2, 512),
        (AsyncBinary, 2, 528),
        (AsyncBinaryTerms, 2, 543),
        (F.Close, 1, 567),
        (D.Truncate, 1, 585),
        (D.Truncate, 2, 605),
        (BinaryTruncate, 2, 612),
        (Reopen, 2, 631),
        (Reopen, 3, 653),
        (BinaryReopen, 3, 663),
        (NextFile, 1, 688),
        (Increment, 1, 704),
        (ChangeSize, 2, 746),
        (ChangeNotify, 3, 756),
        (ChangeHeader, 2, 766),
        (D.Sync, 1, 779),
        (Block, 1, 787),
        (Block, 2, 809),
        (Unblock, 1, 819),
        (FormatError, 1, 831),
        (PidName, 1, 952),
        (All, 0, 1188),
        (StartLog, 1, 1192),
        (F.Start, 0, 1198),
        (InternalOpen, 2, 1202),
        (OpenFiles, 1, 1210),
        (CloseFiles, 1, 1218),
        (Init, 2, 1337),
        (Continue, 3, 1842),
        (TerminateSystem, 4, 1847),
        (ChangeSystem, 4, 1855),
        (DoInfo, 2, 2320),
        (DoLog, 2, 2417),
        (DoSync, 1, 2519)
    ];
}
