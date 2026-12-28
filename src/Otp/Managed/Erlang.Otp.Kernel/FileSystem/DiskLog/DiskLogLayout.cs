// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class DiskLogLayout
{
    internal const int Version = 2;
    internal const int OldVersion = 1;
    internal const int Word = sizeof(uint);
    internal const int Wide = sizeof(ulong);
    internal const int FilePrefix = 8;
    internal const int EntryPrefix = 8;
    internal const int DigestLength = 16;
    internal const int CheckedEntry = 65528;
    internal const int ChunkBytes = 65536;
    internal const int WriteBuffer = 65536;
    internal const int FlushMilliseconds = 2000;
    internal const int MaximumFiles = 65000;
    internal const int IndexPrefix = 10;
    internal const int LegacyPrefix = 5;
    internal const int IndexMarker = 6;
    internal const int GzipWindow = 31;
    internal const int GzipMemory = 8;
    internal const int CompressBytes = 100000;
    internal const int SizeSlot = 1;
    internal const int InodeSlot = 11;
    internal const uint OldMagic = 203500599;
    internal const uint Magic = 1649888321;
    internal static ReadOnlySpan<byte> LogMagic => [1, 2, 3, 4];
    internal static ReadOnlySpan<byte> Opened => [6, 7, 8, 9];
    internal static ReadOnlySpan<byte> Closed => [99, 88, 77, 11];
}
