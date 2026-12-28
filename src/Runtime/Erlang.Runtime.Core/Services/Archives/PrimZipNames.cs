// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.

namespace Erlang;

internal static class PrimZipNames
{
    internal const string Module = "prim_zip";
    internal const string Source = "prim_zip.erl";
    internal const string Fold = "foldl";
    internal const string Splitter = "splitter";
    internal const string SplitList = "split_iolist";
    internal const string SkipList = "skip_iolist";
    internal const string Skipper = "skipper";
    internal const string Archive = "primzip";
    internal const string Entry = "primzip_file";
    internal const string Central = "cd_file_header";
    internal const string FileInfo = "file_info";
    internal const string ReadMetadata = "read_file_info";
    internal const string SetInfo = "set_file_info";
    internal const string Raw = "raw";
    internal const string Seek = "seek";
    internal const string Current = "cur";
    internal const string Beginning = "bof";
    internal const string ReadWrite = "read_write";
    internal const string Regular = "regular";
    internal const string Undefined = "undefined";
    internal const string True = "true";
    internal const string False = "false";
    internal const string File = "file";
    internal const string Line = "line";
    internal const string IolistSize = "iolist_size";
    internal const string IolistToBinary = "iolist_to_binary";
    internal const string SplitBinary = "split_binary";
    internal const string LocalTime = "localtime";
    internal const string Add = "+";
    internal const string Subtract = "-";
    internal const string Append = "++";
    internal const string InvalidEnd = "bad_eocd";
    internal const string InvalidDirectory = "bad_central_directory";
    internal const string InvalidHeader = "bad_local_file_header";
    internal const string InvalidOffset = "bad_local_file_offset";
    internal const string Unsupported = "unsupported_compression";
    internal const string BadFilter = "illegal_filter";
    internal const string FilterThrow = "filter_fun_throw";
    internal const string Filter = "-filter_fun/0-fun-0-";
    internal const string Include = "-include_acc/3-fun-0-";
    internal const string Memory = "binary_io";
    internal const string Disk = "prim_file_io";
    internal const string Info = "-get_cd_loop/11-fun-0-";
    internal const string Payload = "-get_cd_loop/11-fun-1-";
    internal const string IncludeNew = "-get_cd_loop/11-fun-2-";
    internal const string Last = "last";
    internal const string FoldEntries = "do_foldl";
    internal const string FoldOptions = "lists_foldl";
    internal const string ToInfo = "cd_file_header_to_file_info";
    internal const string GetFile = "get_z_file";

    internal static readonly (string Name, int Arity)[] Exports =
    [
        (LocalFileNames.Open, 1), (LocalFileNames.Open, 3), (Fold, 3), (LocalFileNames.Close, 1), (Splitter, 3)
    ];

    // Local closure order and environment shape in the OTP 29.2.1 FunT.
    internal static readonly (string Name, int Arity, int Captures)[] Functions =
    [
        (Filter, 2, 0), (Include, 2, 1), (Memory, 2, 0), (Disk, 2, 0),
        (Info, 0, 2), (Payload, 0, 4), (IncludeNew, 2, 1)
    ];
}
