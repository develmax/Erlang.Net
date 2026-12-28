// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class CompressedFileNames
{
    internal const string Format = "compressed";
    internal const string FirstMember = "compressed_one";
    internal const string Zstd = "zstd";
    internal const string ZstdUnavailable = "The zstd file modes require a separate zstd codec";
    internal const string Active = "opened_active";
    internal const string Passthrough = "opened_passthrough";
    internal const string Choose = "choose_state";
    internal const string ResetCodec = "reset";
    internal const string Flush = "flush";
    internal const string DeviceIo = "eio";
    internal const string DeflateFun = "-init/1-fun-0-";
    internal const string FlushFun = "-init/1-fun-1-";
    internal const string ChooseFun = "-init_zlib/3-fun-0-";
    internal const string InflateFun = "-init_zlib/3-fun-1-";
    internal const string ResetFun = "-init_zlib/3-fun-2-";
    internal const int DeflateIndex = 2;
    internal const int FlushIndex = 3;
    internal const int ChooseIndex = 0;
    internal const int InflateIndex = 1;
    internal const int ResetIndex = 2;
    internal const int Chunk = 8 << 10;
    internal const int Fill = 4 << 20;
    internal const int MagicLength = 2;
    internal const byte Return = 13;
    internal const byte Newline = 10;
}
