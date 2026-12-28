// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private sealed record EndRecord(
        uint Disk,
        ulong Count,
        ulong Offset,
        BitString Comment,
        ulong? Zip64Offset = null
    );

    private async ValueTask<EndRecord> FindEnd(InputChannel input, int maximum)
    {
        int size = EndLength;
        while (true)
        {
            await input.Seek(F.Eof, -size);
            Term block;
            using (Frame(N.EndOfDirectory, 4, 2037))
                block = await input.Read(size);
            if (block is BitString binary && FindRecord(binary.ByteSpan) is { } record)
            {
                if (record.Zip64Offset is not { } location) return record;
                await input.Seek(N.Bof, location);
                var prefix = await input.Read(End64Prefix);
                if (prefix is Atom { Name: F.Eof })
                    throw Match(Term.Tuple(prefix, input.State));
                if (prefix is not BitString { ByteLength: End64Prefix } start || U32(start.ByteSpan) != End64Signature)
                    throw Throw(N.BadEnd64);
                ulong length = U64(start.ByteSpan[sizeof(uint)..]);
                // Avoid requesting an unbounded file read for a malformed
                // locator. A valid record cannot extend beyond the image.
                if (length > MaxMemory) throw Throw(N.BadEnd64);
                var body = await input.Read(length);
                if (body is Atom { Name: F.Eof }) throw Match(Term.Tuple(body, input.State));
                if (body is not BitString data || data.ByteLength < End64Length || (ulong)data.ByteLength != length)
                    throw Throw(N.BadEnd64);
                _ = Extras(data.ByteSpan[End64Length..]);

                return new EndRecord(
                    U32(data.ByteSpan[4..]),
                    U64(data.ByteSpan[20..]),
                    U64(data.ByteSpan[36..]),
                    record.Comment
                );
            }
            if (size == maximum) throw Throw(N.BadEnd);
            size = Math.Min(size * 2, maximum);
        }
    }

    private static EndRecord? FindRecord(ReadOnlySpan<byte> block)
    {
        for (int offset = 0; offset + EndLength <= block.Length; offset++)
        {
            var data = block[offset..];
            if (U32(data) != EndSignature || EndLength + U16(data[20..]) != data.Length)
                continue;
            ushort disk = U16(data[4..]);
            ushort first = U16(data[6..]);
            ushort onDisk = U16(data[8..]);
            ushort total = U16(data[10..]);
            uint length = U32(data[12..]);
            uint position = U32(data[16..]);
            bool overflow = disk == ushort.MaxValue || first == ushort.MaxValue
                || length == uint.MaxValue || position == uint.MaxValue;
            bool locator = offset >= LocatorLength && U32(block[(offset - LocatorLength)..]) == LocatorSignature;
            if (locator)
            {
                if (!overflow && (onDisk != ushort.MaxValue || total != ushort.MaxValue)) return null;
            }
            else if (overflow || onDisk == ushort.MaxValue || total == ushort.MaxValue)
                return null;
            ulong? extended = locator ? U64(block[(offset - LocatorLength + 8)..]) : null;

            return new EndRecord(
                disk,
                total,
                position,
                new BitString(data[EndLength..]),
                extended
            );
        }

        return null;
    }
}
