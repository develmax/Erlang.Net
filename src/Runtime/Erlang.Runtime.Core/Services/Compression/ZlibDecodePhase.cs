// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
namespace Erlang;

internal enum ZlibDecodePhase
{
    Block,
    StoredLength,
    Stored,
    DynamicCounts,
    CodeLengths,
    Alphabet,
    RepeatedLength,
    Symbol,
    Literal,
    MatchLength,
    DistanceSymbol,
    Distance,
    Match,
    End
}
