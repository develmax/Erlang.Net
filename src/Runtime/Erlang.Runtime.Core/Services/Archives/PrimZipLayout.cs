// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.

namespace Erlang;

internal static class PrimZipLayout
{
    internal const int Unit = BitStringLayout.BitsPerByte;
    internal const uint EndSignature = 0x06054b50;
    internal const uint DirectorySignature = 0x02014b50;
    internal const uint FileSignature = 0x04034b50;
    internal const int EndLength = 22;
    internal const int HeaderLength = 46;
    internal const int FileHeaderLength = 30;
    internal const int MaximumSearch = ushort.MaxValue;
    internal const int Descriptor = 8;
    internal const int DescriptorBytes = 12;
    internal const int Stored = 0;
    internal const int Deflated = 8;
    internal const int RawInflate = -15;
    internal const int DirectoryFields = 17;
    internal const int TimeIndex = 5;
    internal const int DateIndex = 6;
    internal const int SizeIndex = 9;
    internal const int FirstYear = 1980;
    internal const int Mode = 54; // 8#066 in prim_zip.erl
    internal const int ArchiveFields = 5;
    internal const int Files = 1;
    internal const int StreamIndex = 2;
    internal const int Input = 3;
    internal const int State = 4;
    internal const int SplitLine = 613;
    internal const int SplitListLine = 608;
    internal const int SkipListLine = 631;
    internal const int SkipLine = 639;
    internal const int LastLine = 670;
    internal const int MemoryLine = 402;
    internal const int DiskLine = 350;
    internal const int GetFileLine = 177;
    internal const int ToInfoLine = 480;
    internal const int FoldEntriesLine = 118;
    internal const int FoldOptionsLine = 157;
    internal const int FilterLine = 64;
}
