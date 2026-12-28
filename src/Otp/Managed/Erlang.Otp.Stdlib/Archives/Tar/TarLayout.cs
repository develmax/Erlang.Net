// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;

namespace Erlang;

internal static class TarLayout
{
    internal const int BlockSize = 512;
    internal const int ChunkSize = 65536;
    internal const int GzipWindow = 31;
    internal const int DefaultMode = 0x81a4; // 8#100644
    internal const int TypeMask = 0xf000;
    internal const int CharacterMode = 0x2000;
    internal const int BlockMode = 0x6000;
    internal const int FifoMode = 0x1000;
    internal const int MaxMemory = int.MaxValue / BitStringLayout.BitsPerByte;
    internal const int InfoLength = 14;
    internal const int InfoSize = 1;
    internal const int InfoType = 2;
    internal const int InfoAccessed = 4;
    internal const int InfoModified = 5;
    internal const int InfoCreated = 6;
    internal const int InfoMode = 7;
    internal const int InfoMajor = 9;
    internal const int InfoMinor = 10;
    internal const int InfoUser = 12;
    internal const int InfoGroup = 13;

    internal const int NameOffset = 0;
    internal const int NameLength = 100;
    internal const int ModeOffset = 100;
    internal const int UserOffset = 108;
    internal const int GroupOffset = 116;
    internal const int SizeOffset = 124;
    internal const int MtimeOffset = 136;
    internal const int ChecksumOffset = 148;
    internal const int TypeOffset = 156;
    internal const int LinkOffset = 157;
    internal const int MagicOffset = 257;
    internal const int VersionOffset = 263;
    internal const int UnameOffset = 265;
    internal const int GnameOffset = 297;
    internal const int MajorOffset = 329;
    internal const int MinorOffset = 337;
    internal const int PrefixOffset = 345;
    internal const int PrefixLength = 155;
    internal const int StarPrefixLength = 131;
    internal const int StarAtimeOffset = 476;
    internal const int StarCtimeOffset = 488;
    internal const int StarTrailerOffset = 508;
    internal const int GnuSparseOffset = 386;
    internal const int GnuInitialEntries = 4;
    internal const int GnuRealSizeOffset = 483;
    internal const int SmallLength = 8;
    internal const int LargeLength = 12;
    internal const int OwnerLength = 32;
    internal const int SparseLength = 2 * LargeLength;
    internal const int Billion = 1_000_000_000;
    internal const int Million = 1_000_000;
    internal const int NanoDigits = 9;
    internal const byte FileType = (byte)'0';
    internal const byte HardLinkType = (byte)'1';
    internal const byte SymlinkType = (byte)'2';
    internal const byte CharacterType = (byte)'3';
    internal const byte BlockType = (byte)'4';
    internal const byte DirectoryType = (byte)'5';
    internal const byte FifoType = (byte)'6';
    internal const byte ContinuousType = (byte)'7';
    internal const byte ExtendedType = (byte)'x';
    internal const byte LongNameType = (byte)'L';
    internal const byte LongLinkType = (byte)'K';
    internal const byte SparseType = (byte)'S';
    internal static ReadOnlySpan<byte> Magic => "ustar\0"u8;
    internal static ReadOnlySpan<byte> Version => "00"u8;
    internal static ReadOnlySpan<byte> GnuMagic => "ustar "u8;
    internal static ReadOnlySpan<byte> GnuVersion => " \0"u8;
    internal static ReadOnlySpan<byte> StarTrailer => "tar\0"u8;

    internal static BigInteger Number(Term value) => value is Integer number ? number.Value
        : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    internal static int Padding(BigInteger size)
    {
        var extra = size % BlockSize;
        if (extra.IsZero) return 0;
        var count = BlockSize - (size <= BlockSize ? size : extra);
        if (count > MaxMemory) throw new ErlangException(TarNames.SystemLimit);

        return (int)count;
    }
}
