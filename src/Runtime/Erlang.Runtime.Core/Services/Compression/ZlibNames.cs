// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
namespace Erlang;

internal static class ZlibNames
{
    internal const string Module = CodeLibraryDependencies.Zlib;
    internal const string Open = "open";
    internal const string Close = "close";
    internal const string Transfer = "set_controlling_process";
    internal const string DeflateInit = "deflateInit";
    internal const string DeflateSetDictionary = "deflateSetDictionary";
    internal const string DeflateReset = "deflateReset";
    internal const string DeflateParams = "deflateParams";
    internal const string Deflate = "deflate";
    internal const string DeflateEnd = "deflateEnd";
    internal const string InflateInit = "inflateInit";
    internal const string InflateSetDictionary = "inflateSetDictionary";
    internal const string InflateGetDictionary = "inflateGetDictionary";
    internal const string InflateReset = "inflateReset";
    internal const string Inflate = "inflate";
    internal const string InflateEnd = "inflateEnd";
    internal const string SafeInflate = "safeInflate";
    internal const string Compress = "compress";
    internal const string Uncompress = "uncompress";
    internal const string Zip = "zip";
    internal const string Unzip = "unzip";
    internal const string Gzip = "gzip";
    internal const string Gunzip = "gunzip";

    internal const string NoCompression = "none";
    internal const string DefaultLevel = "default";
    internal const string Fast = "best_speed";
    internal const string Best = "best_compression";
    internal const string Method = "deflated";
    internal const string DefaultStrategy = "default";
    internal const string Filtered = "filtered";
    internal const string Huffman = "huffman_only";
    internal const string RunLength = "rle";
    internal const string NoFlush = "none";
    internal const string SyncFlush = "sync";
    internal const string FullFlush = "full";
    internal const string Finish = "finish";
    internal const string Reset = "reset";
    internal const string Cut = "cut";
    internal const string Error = "error";
    internal const string Ok = "ok";
    internal const string Finished = "finished";
    internal const string Continue = "continue";
    internal const string NeedDictionary = "need_dictionary";
    internal const string ExceptionOnNeedDict = "exception_on_need_dict";
    internal const string True = "true";
    internal const string False = "false";

    internal const string WrongProcess = "not_on_controlling_process";
    internal const string Uninitialized = "not_initialized";
    internal const string AlreadyInitialized = "already_initialized";
    internal const string InvalidLevel = "bad_compression_level";
    internal const string InvalidMethod = "bad_compression_method";
    internal const string InvalidStrategy = "bad_compression_strategy";
    internal const string InvalidWindow = "bad_windowbits";
    internal const string InvalidMemory = "bad_memlevel";
    internal const string InvalidFlush = "bad_flush_mode";
    internal const string InvalidEos = "bad_eos_behavior";
    internal const string DataError = "data_error";
    internal const string StreamError = "stream_error";
    internal const string BadOption = "case_clause";
    internal const string MalformedOptions = "function_clause";

    // The original on_load/0 entry point belongs to the native loader.
    internal static readonly (string Function, int Arity)[] Signatures =
    [
        (Open, 0), (Close, 1), (Transfer, 2),
        (DeflateInit, 1), (DeflateInit, 2), (DeflateInit, 6),
        (DeflateSetDictionary, 2), (DeflateReset, 1), (DeflateParams, 3),
        (Deflate, 2), (Deflate, 3), (DeflateEnd, 1),
        (InflateInit, 1), (InflateInit, 2), (InflateInit, 3),
        (InflateSetDictionary, 2), (InflateGetDictionary, 1), (InflateReset, 1),
        (Inflate, 2), (Inflate, 3), (InflateEnd, 1), (SafeInflate, 2),
        (Compress, 1), (Uncompress, 1), (Zip, 1), (Unzip, 1), (Gzip, 1), (Gunzip, 1)
    ];
}
