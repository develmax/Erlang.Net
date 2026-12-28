// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
namespace Erlang;

internal static class ZlibFormat
{
    internal const int InputChunk = 8 << 10;
    internal const int DeflateOutputChunk = 8 << 10;
    internal const int InflateOutputChunk = 16 << 10;
    internal const int DefaultWindow = 15;
    internal const int MinimumWindow = 8;
    internal const int RawWindow = -DefaultWindow;
    internal const int GzipFlag = 16;
    internal const int AutomaticFlag = 32;
    internal const int GzipWindow = GzipFlag + DefaultWindow;
    internal const int MaximumWindow = AutomaticFlag + DefaultWindow;
    internal const int WindowMask = 15;
    internal const int DefaultMemory = 8;
    internal const int MinimumMemory = 1;
    internal const int MaximumMemory = 9;
    internal const int DefaultCompression = 6;
    internal const int BestCompression = 9;
    internal const int Fastest = 1;
    internal const int Store = 0;
    internal const int MinimumZlibBytes = 8;
    internal const int HeaderCheck = 31;
    internal const int DictionaryFlag = 32;
    internal const int WindowShift = 4;
    internal const int MethodMask = 15;
    internal const int DeflateMethod = 8;
    internal const int LevelShift = 6;
    internal const byte GzipStart = 0x1f;
    internal const byte GzipSecond = 0x8b;
    internal const byte ReservedFlags = 0xe0;
    internal const byte WithHeaderCrc = 2;
    internal const byte WithExtra = 4;
    internal const byte WithName = 8;
    internal const byte WithComment = 16;
    internal const byte BestFlag = 2;
    internal const byte FastFlag = 4;
    internal const byte WindowsSystem = 10;
    internal const byte UnixSystem = 3;
    internal const int GzipHeaderSize = 10;
    internal const int GzipMethodOffset = 2;
    internal const int GzipFlagOffset = 3;
    internal const int GzipMethodEnd = 4;
    internal const int GzipTrailerSize = 8;
    internal const int ZlibTrailerSize = 4;
    internal const int ByteBits = 8;
    internal const int StoredBlockHeader = 5;
}
