// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/ram_file.erl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;

namespace Erlang;

internal static class RamFileNames
{
    internal const string Source = "ram_file.erl";
    internal const string GetFile = "get_file";
    internal const string GetSize = "get_size";
    internal const string Exit = "EXIT";
    internal const string Died = "port_died";
    internal const string MalformedHandle = "ram_file requires a port in the file descriptor data field";
    internal const string Malformed = "bad_response_from_port";
    internal const string ListToAtom = "list_to_atom";
    internal const string Collect = "garbage_collect";
    internal const string Normal = "normal";
    internal const string RandomAdvice = "random";
    internal const string Sequential = "sequential";
    internal const string WillNeed = "will_need";
    internal const string DontNeed = "dont_need";
    internal const string NoReuse = "no_reuse";
    internal const int AdviceSegment = 317;
    internal const int AllocationSegment = 338;
    internal const int SignedPair = 2 * sizeof(long);
    internal const int ByteBits = 8;
    internal static readonly (string Name, int Arity, int Line)[] Exports =
    [
        (F.Open, 2, 103), (F.Close, 1, 116), (F.Read, 2, 119), (F.Write, 2, 148),
        (F.Copy, 3, 159), (F.DataSync, 1, 167), (F.Sync, 1, 170), (F.Truncate, 1, 173),
        (F.Seek, 2, 176), (F.Pread, 2, 188), (F.Pread, 3, 216), (F.Pwrite, 2, 236),
        (F.Pwrite, 3, 273), (F.Indirect, 3, 290), (GetFile, 1, 300), (GetSize, 1, 310),
        (F.Advise, 4, 315), (F.Allocate, 3, 337)
    ];
}
