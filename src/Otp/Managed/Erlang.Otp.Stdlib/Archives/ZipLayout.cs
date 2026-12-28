// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.

namespace Erlang;

internal static class ZipLayout
{
    internal const int ReadChunk = 16 * 1024;
    internal const int WriteChunk = 8 * 1024;
    internal const int RawWindow = -15;
    internal const int DeflateMemory = 8;
    internal const int MinCompress = 10;
    internal const int Stored = 0;
    internal const int Deflated = 8;
    internal const int OsUnix = 3;
    internal const int StoreVersion = 10;
    internal const int DeflateVersion = 20;
    internal const int Zip64Version = 45;
    internal const int MadeBy = 61;
    internal const int Utf8 = 0x800;
    internal const int Descriptor = 8;
    internal const int DescriptorBytes = 12;
    internal const int Zip64 = 0x0001;
    internal const int ExtendedTime = 0x5455;
    internal const int Unix3 = 0x7875;
    internal const int RegularMode = 0x1a4; // 8#644
    internal const int DirectoryMode = 0x1e4; // 8#744
    internal const int Permissions = 0x1ff;
    internal const int FirstYear = 1980;
    internal const uint LocalSignature = 0x04034b50;
    internal const int LocalLength = 30;
    internal const int CrcOffset = 14;
    internal const int Zip64CompressedOffset = 12;
    internal const uint CentralSignature = 0x02014b50;
    internal const int CentralLength = 46;
    internal const uint EndSignature = 0x06054b50;
    internal const int EndLength = 22;
    internal const uint LocatorSignature = 0x07064b50;
    internal const int LocatorLength = 20;
    // OTP includes the locator body, excluding its signature, in the window.
    internal const int SearchLimit = ushort.MaxValue + EndLength + LocatorLength - sizeof(uint);
    internal const uint End64Signature = 0x06064b50;
    internal const int End64Length = 44;
    internal const int End64Prefix = 12;
    internal const int MaxMemory = int.MaxValue / BitStringLayout.BitsPerByte;
    internal const int FileInfoLength = 14;
    internal const int Size = 1;
    internal const int Kind = 2;
    internal const int Accessed = 4;
    internal const int Modified = 5;
    internal const int Created = 6;
    internal const int Mode = 7;
    internal const int User = 12;
    internal const int Group = 13;
    internal const int EntryName = 1;
    internal const int EntryInfo = 2;
    internal const int EntryComment = 3;
    internal const int EntryOffset = 4;
    internal const int EntryCompressed = 5;
    internal const int StateComment = 1;
    internal const int StateFiles = 2;
    internal const int StateInput = 3;
    internal const int StateReader = 4;
    internal const int StateWriter = 5;
    internal const int StateZlib = 6;
    internal const int StateCwd = 7;
    internal const int StateSkipDirs = 8;
    internal const int StateExtras = 9;
}
