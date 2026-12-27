// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
namespace Erlang;

internal static class ZlibCoding
{
    internal const int MinimumMatch = 3;
    internal const int MaximumMatch = 258;
    internal const int Lookahead = MaximumMatch + MinimumMatch + 1;
    internal const int LastFastLevel = 3;
    internal const int FilterThreshold = 5;
    internal const int LongMatchDistance = 4096;
    internal const int HistoryHashOffset = 7;
    internal const int SymbolCountOffset = 6;
    internal const int PendingLengthOffset = 8;
    internal const int DynamicBlock = 2;
    internal const int MaxTreeBits = 7;
    internal const int MaxRepeats = 6;
    internal const int MaxShortZero = 10;
    internal const int MaxLongZero = 138;
    internal const int BlockHeader = DeflateFormat.FinalFlagBits + DeflateFormat.BlockKindBits;
    internal const int RepeatThreshold = 3;
    internal const int StoredOverhead = 4;
    internal const int MatchPruningShift = 2;
    internal const int NormalizedMinimumBits = 9;

    internal static readonly (int Good, int Lazy, int Nice, int Chain)[] Search =
    [
        (0, 0, 0, 0),
        (4, 4, 8, 4),
        (4, 5, 16, 8),
        (4, 6, 32, 32),
        (4, 4, 16, 16),
        (8, 16, 32, 32),
        (8, 16, 128, 128),
        (8, 32, 128, 256),
        (32, 128, 258, 1024),
        (32, 258, 258, 4096)
    ];
}
