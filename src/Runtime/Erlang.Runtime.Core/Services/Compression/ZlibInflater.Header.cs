// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using System.Buffers.Binary;
using static Erlang.ZlibFormat;
using static Erlang.ZlibNames;
using P = Erlang.ZlibMemberPhase;

namespace Erlang;

internal sealed partial class ZlibInflater
{
    private readonly byte[] header = new byte[GzipHeaderSize];
    private int at;
    private byte flags;
    private int extra;
    private uint headerChecksum;

    private byte ReadHeaderByte()
    {
        byte value = input.Take();
        headerChecksum = ErlangChecksums.Crc(headerChecksum, [value]);

        return value;
    }

    private void ReadField(int length, bool collectChecksum = false)
    {
        while (at < length)
        {
            var value = collectChecksum ? ReadHeaderByte() : input.Take();
            header[at++] = value;
        }
        at = 0;
    }

    private void BeginHeader()
    {
        ReadField(sizeof(ushort));
        if (bits >= GzipFlag && header[0] == GzipStart && header[1] == GzipSecond)
        {
            gzip = true;
            checksum = 0;
            headerChecksum = ErlangChecksums.Crc(0, header.AsSpan(0, sizeof(ushort)));
            at = sizeof(ushort);
            phase = P.GzipHeader;

            return;
        }
        int width = (header[0] >> WindowShift) + MinimumWindow;
        int max = bits & WindowMask;
        if (bits is >= GzipFlag and < AutomaticFlag || width > DefaultWindow || max != 0 && width > max
            || BinaryPrimitives.ReadUInt16BigEndian(header) % HeaderCheck != 0 || (header[0] & MethodMask) != DeflateMethod)
            throw new InvalidDataException();
        if (max == 0) history = new ZlibHistory(width);
        checksum = 1;
        phase = (header[1] & DictionaryFlag) == 0 ? P.Payload : P.DictionaryId;
    }

    private void ReadHeader()
    {
        switch (phase)
        {
            case P.Prefix:
                BeginHeader();
                break;
            case P.DictionaryId:
                ReadField(sizeof(uint));
                requiredDictionary = BinaryPrimitives.ReadUInt32BigEndian(header);
                phase = P.Dictionary;
                break;
            case P.GzipHeader:
                if (at < GzipMethodEnd)
                {
                    while (at < GzipMethodEnd)
                    {
                        var value = ReadHeaderByte();
                        header[at++] = value;
                    }
                    if (header[GzipMethodOffset] != DeflateMethod || (header[GzipFlagOffset] & ReservedFlags) != 0)
                        throw new InvalidDataException();
                }
                ReadField(GzipHeaderSize, true);
                flags = header[GzipFlagOffset];
                phase = P.GzipExtraSize;
                break;
            case P.GzipExtraSize:
                if ((flags & WithExtra) != 0)
                {
                    ReadField(sizeof(ushort), true);
                    extra = BinaryPrimitives.ReadUInt16LittleEndian(header);
                }
                phase = P.GzipExtra;
                break;
            case P.GzipExtra:
                while (extra > 0)
                {
                    ReadHeaderByte();
                    extra--;
                }
                phase = P.GzipName;
                break;
            case P.GzipName:
                if ((flags & WithName) != 0) SkipText();
                phase = P.GzipComment;
                break;
            case P.GzipComment:
                if ((flags & WithComment) != 0) SkipText();
                phase = P.GzipChecksum;
                break;
            case P.GzipChecksum:
                if ((flags & WithHeaderCrc) != 0)
                {
                    ReadField(sizeof(ushort));
                    if ((ushort)headerChecksum != BinaryPrimitives.ReadUInt16LittleEndian(header))
                        throw new InvalidDataException();
                }
                phase = P.Payload;
                break;
            default:
                throw new InvalidDataException();
        }
    }

    private void SkipText()
    {
        while (ReadHeaderByte() != 0)
        {
            // Consume the optional zero-terminated field without buffering it.
        }
    }

    private void ReadTrailer()
    {
        ReadField(gzip ? GzipTrailerSize : ZlibTrailerSize);
        if (gzip)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != checksum
                || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(sizeof(uint))) != size)
                throw new InvalidDataException();
        }
        else if (BinaryPrimitives.ReadUInt32BigEndian(header) != checksum)
        {
            throw new InvalidDataException();
        }
        phase = P.Finished;
    }
}
