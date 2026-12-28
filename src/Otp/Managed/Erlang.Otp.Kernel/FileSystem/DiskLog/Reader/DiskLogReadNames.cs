// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server,wrap_log_reader}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;

namespace Erlang;

internal static class DiskLogReadNames
{
    internal const string Log = DiskLogReadLibraryNames.Log;
    internal const string Server = DiskLogReadLibraryNames.Server;
    internal const string Reader = DiskLogReadLibraryNames.Reader;
    internal const string LogSource = "disk_log.erl";
    internal const string ServerSource = "disk_log_server.erl";
    internal const string WrapSource = "wrap_log_reader.erl";
    internal const string GetPid = "get_log_pid";
    internal const string Table = "disk_log_names";
    internal const string Node = ErlangProcessQueryNames.Node;
    internal const string Info = "info";
    internal const string ChunkInfo = "chunk_info";
    internal const string ChunkStep = "chunk_step";
    internal const string BinaryChunk = "bchunk";
    internal const string Decode = "ichunk_end";
    internal const string NoLog = "no_such_log";
    internal const string NoContinuation = "no_continuation";
    internal const string Stopped = "disk_log_stopped";
    internal const string Record = "wrap_reader";
    internal const string One = "one";
    internal const string FileMissing = "file_not_found";
    internal const string IndexMissing = "index_file_not_found";
    internal const string Wrapped = "is_wrapped";
    internal const string Time = "datetime_to_gregorian_seconds";
    internal const string Unused = "foo";
    internal const string Pair = "value";
    internal const string File = "file";
    internal const int Mtime = 5;
    internal const int FileInfoSize = 14;
    internal static readonly (string Function, int Arity, int Line)[] Lookup = [(GetPid, 1, 63)];
    internal static readonly (string Function, int Arity, int Line)[] Read =
    [
        (Info, 1, 940),
        (D.Chunk, 2, 982),
        (D.Chunk, 3, 1024),
        (Decode, 2, 1041),
        (BinaryChunk, 2, 1102),
        (BinaryChunk, 3, 1114),
        (ChunkStep, 3, 1159),
        (ChunkInfo, 1, 1179)
    ];
    internal static readonly (string Function, int Arity, int Line)[] Wrap =
    [
        (F.Open, 1, 97),
        (F.Open, 2, 135),
        (F.Close, 1, 161),
        (D.Chunk, 1, 175),
        (D.Chunk, 2, 211)
    ];
}
