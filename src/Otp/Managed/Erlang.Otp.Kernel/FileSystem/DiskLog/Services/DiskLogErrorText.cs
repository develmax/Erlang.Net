// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class DiskLogErrorText
{
    internal const string Node = "~p: ";
    internal const string BadArgument = "The argument ~p is missing, not recognized or not wellformed~n";
    internal const string Size = "The given size ~p does not match the size ~p found on the disk log size file~n";
    internal const string ReadOnly = "The disk log ~tp has been opened read-only, but the requested operation needs read-write access~n";
    internal const string External = "The requested operation can only be applied on internally formatted disk logs, but ~tp is externally formatted~n";
    internal const string Blocked = "The blocked disk log ~tp does not queue requests, or the log has been blocked by the calling process~n";
    internal const string Full = "The halt log ~tp is full~n";
    internal const string NotBlocked = "The disk log ~tp is not blocked~n";
    internal const string NotOwner = "The pid ~tp is not an owner of the disk log~n";
    internal const string NotBlocker = "The disk log ~tp is blocked, but only the blocking pid can unblock a disk log~n";
    internal const string TooSmall = "The current size ~p of the halt log ~tp is greater than the requested new size~n";
    internal const string Halt = "The halt log ~tp cannot be wrapped~n";
    internal const string SameFile = "Current and new file name of the disk log ~tp are the same~n";
    internal const string Mismatch = "The value ~tp of the disk log option ~p does not match the current value ~tp~n";
    internal const string AlreadyOpen = "The disk log ~tp has already opened another file~n";
    internal const string OpenReadWrite = "The disk log ~tp has already been opened read-write~n";
    internal const string OpenReadOnly = "The disk log ~tp has already been opened read-only~n";
    internal const string NotWrap = "The requested operation cannot be applied since ~tp is not an internally formatted disk log~n";
    internal const string Missing = "There is no disk log with the given name~n";
    internal const string NoNode = "There seems to be no node up that can handle the request~n";
    internal const string Corrupt = "The disk log file \"~ts\" contains corrupt data~n";
    internal const string Repair = "The disk log file \"~ts\" has not been closed properly and needs repair~n";
    internal const string NotLog = "The file \"~ts\" is not a wrap log file~n";
    internal const string InvalidHeader = "The disk log header is not wellformed: ~p~n";
    internal const string End = "An attempt was made to step outside a not yet full wrap log~n";
    internal const string Index = "The wrap log index file \"~ts\" cannot be used~n";
    internal const string Continuation = "The term ~p is not a chunk continuation~n";
    internal const string File = "\"~ts\": ~tp~n";
    internal const string Unknown = "~tp~n";
}
