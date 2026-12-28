// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using System.Numerics;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using D = Erlang.DiskLogStorageNames;
using H = Erlang.DiskLogLayout;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogStorage
{
    private static BitString NewIndex(BigInteger current)
    {
        byte[] data = new byte[H.IndexPrefix];
        data[H.LegacyPrefix] = H.Version;
        WriteEntry(data.AsSpan(H.IndexMarker), current, H.Word);

        return new BitString(data);
    }

    private async ValueTask WriteAt(
        Term descriptor,
        Term file,
        BigInteger position,
        BigInteger value,
        int width
    )
    {
        byte[] data = new byte[width];
        WriteEntry(data, value, width);
        var reply = await File(
            F.Pwrite,
            descriptor,
            Number(position),
            new BitString(data)
        );
        if (!IsOk(reply)) throw Throw(FileError(file, reply));
    }

    private async ValueTask<(int Offset, int Width)> UpdateIndexHeader(Term descriptor, Term file, BigInteger current)
    {
        var first = await File(F.Read, descriptor, I(H.IndexMarker));
        if (first is Atom { Name: K.Eof })
        {
            await CheckedWrite(descriptor, file, NewIndex(current));

            return (H.IndexPrefix, H.Wide);
        }
        if (first is not TupleTerm { Items: [Atom { Name: K.Ok }, BitString prefix] } || prefix.ByteLength == 0)
            throw Throw(FileError(file, first));
        if (prefix.ByteLength == H.IndexMarker && prefix.ByteSpan[..H.LegacyPrefix].IndexOfAnyExcept((byte)0) == -1)
        {
            await WriteAt(
                descriptor,
                file,
                H.IndexMarker,
                current,
                H.Word
            );

            return (H.IndexPrefix, H.Wide);
        }
        if (prefix.ByteSpan[0] == 0)
        {
            await WriteAt(
                descriptor,
                file,
                1,
                current,
                H.Word
            );

            return (H.LegacyPrefix, H.Word);
        }
        var all = await File(F.ReadFile, file);
        if (all is not TupleTerm { Items: [Atom { Name: K.Ok }, BitString content] })
            throw Throw(FileError(file, all));
        _ = await Seek(descriptor, file, A(D.Begin));
        if ((content.ByteLength - 1) % H.Word != 0) throw Throw(Failure(D.InvalidIndex, file));
        // Version zero contains no version word. Promote all existing counters.
        await CheckedWrite(descriptor, file, NewIndex(current));
        byte[] source = content.ToArray();
        var chunk = new byte[H.ChunkBytes];
        int used = 0;
        for (int index = 1; index < source.Length; index += H.Word)
        {
            BinaryPrimitives.WriteUInt64BigEndian(chunk.AsSpan(used), ReadEntry(source.AsSpan(index), H.Word));
            used += H.Wide;
            if (used != chunk.Length) continue;
            await CheckedWrite(descriptor, file, new BitString(chunk));
            used = 0;
        }
        if (used > 0) await CheckedWrite(descriptor, file, new BitString(chunk.AsSpan(0, used)));

        return (H.IndexPrefix, H.Wide);
    }

    private async ValueTask<BigInteger> WriteIndex(
        Term mode,
        Term name,
        BigInteger current,
        BigInteger previous,
        BigInteger count
    )
    {
        if (mode is Atom { Name: D.ReadOnly }) return 0;
        var file = await Extension(name, D.Index);
        var descriptor = await OpenRequired(file);
        try
        {
            var (offset, width) = await UpdateIndexHeader(descriptor, file, current);
            var position = offset + (current - 1) * width;
            if (previous <= 0)
            {
                await WriteAt(
                    descriptor,
                    file,
                    position,
                    count,
                    width
                );

                return 0;
            }
            var old = await File(
                F.Pread,
                descriptor,
                Number(position),
                I(width)
            );
            await WriteAt(
                descriptor,
                file,
                offset + (previous - 1) * width,
                count,
                width
            );
            if (old is Atom { Name: K.Eof }) return 0;
            if (old is TupleTerm { Items: [Atom { Name: K.Ok }, BitString bytes] })
            {
                if (bytes.ByteLength != width) throw Throw(Failure(D.InvalidIndex, file));

                return ReadEntry(bytes.ByteSpan, width);
            }

            throw Throw(FileError(file, old));
        }
        finally
        {
            _ = await File(F.Close, descriptor);
        }
    }

    private async ValueTask TruncateIndex(Term name, BigInteger files)
    {
        var file = await Extension(name, D.Index);
        var descriptor = await OpenRequired(file);
        try
        {
            var reply = await File(F.Read, descriptor, I(H.IndexMarker));
            if (reply is Atom { Name: K.Eof }) return;
            if (IsError(reply)) throw Throw(FileError(file, reply));
            var bytes = (BitString)Matched(reply);
            bool wide = bytes.ByteLength == H.IndexMarker && bytes.ByteSpan[H.LegacyPrefix] == H.Version
                && bytes.ByteSpan[..H.LegacyPrefix].IndexOfAnyExcept((byte)0) == -1;
            var end = wide ? H.IndexPrefix + files * H.Wide : (bytes.ByteSpan[0] == 0 ? H.LegacyPrefix : 1) + files * H.Word;
            if (end <= await FileSize(file)) await TruncateAt(descriptor, file, T(A(D.Begin), Number(end)));
        }
        finally
        {
            _ = await File(F.Close, descriptor);
        }
    }
}
