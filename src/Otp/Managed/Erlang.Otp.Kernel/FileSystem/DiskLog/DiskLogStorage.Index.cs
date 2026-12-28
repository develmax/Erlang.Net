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
    private static (BigInteger Current, BigInteger Items, BigInteger Other, int Count) EmptyIndex
        => (1, 0, 0, 0);

    private static (uint Current, int Offset, int Width) IndexHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return default;
        if (data[0] != 0) return (data[0], 1, H.Word);
        if (data.Length < H.LegacyPrefix) return default;
        uint value = BinaryPrimitives.ReadUInt32BigEndian(data[1..]);
        if (value is > 0 and < H.MaximumFiles) return (value, H.LegacyPrefix, H.Word);
        if (value != 0 || data.Length < H.IndexPrefix || data[H.LegacyPrefix] != H.Version) return default;
        value = BinaryPrimitives.ReadUInt32BigEndian(data[H.IndexMarker..]);

        return value is > 0 and < H.MaximumFiles ? (value, H.IndexPrefix, H.Wide) : default;
    }

    private static ulong ReadEntry(ReadOnlySpan<byte> bytes, int width)
        => width == H.Wide ? BinaryPrimitives.ReadUInt64BigEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);

    private async ValueTask<(BigInteger Current, BigInteger Items, BigInteger Other, int Count)> ReadIndex(Term name)
    {
        var file = await Extension(name, D.Index);
        var opened = await OpenRead(file);
        if (IsError(opened)) return EmptyIndex;
        var descriptor = Matched(opened);
        try
        {
            var response = await File(F.Read, descriptor, I(H.ChunkBytes));
            if (response is not TupleTerm { Items: [Atom { Name: K.Ok }, BitString first] }) return EmptyIndex;
            byte[] bytes = first.ToArray();
            var (current, offset, width) = IndexHeader(bytes);
            if (width == 0) return EmptyIndex;
            int count = 0;
            BigInteger items = 0;
            BigInteger other = 0;
            while (true)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                while (bytes.Length - offset >= width)
                {
                    var value = ReadEntry(bytes.AsSpan(offset), width);
                    count++;
                    if (count == current) items = value;
                    else other += value;
                    offset += width;
                }
                var reply = await File(F.Read, descriptor, I(H.ChunkBytes));
                if (reply is Atom { Name: K.Eof } && offset == bytes.Length) return (current, items, other, count);
                if (reply is not TupleTerm { Items: [Atom { Name: K.Ok }, BitString block] }) return EmptyIndex;
                int carried = bytes.Length - offset;
                byte[] more = new byte[carried + block.ByteLength];
                bytes.AsSpan(offset).CopyTo(more);
                block.ByteSpan.CopyTo(more.AsSpan(carried));
                bytes = more;
                offset = 0;
            }
        }
        finally
        {
            _ = await File(F.Close, descriptor);
        }
    }

    private ValueTask<Term> Display(string format, params Term[] data)
        => data.Length == 0 ? Call(IoModuleNames.Module, D.Format, Term.String(format))
            : Call(
                IoModuleNames.Module,
                D.Format,
                Term.String(format),
                Term.List(data)
            );

    private async ValueTask<Term> PrintIndex(Term file)
    {
        _ = await Display(D.IndexBegin);
        if (await File(F.ReadFile, file) is TupleTerm { Items: [Atom { Name: K.Ok }, BitString first] })
        {
            byte[] bytes = first.ToArray();
            var (current, offset, width) = IndexHeader(bytes);
            if (width != 0)
            {
                _ = await Display(D.IndexCurrent, I(current));
                int count = 0;
                while (bytes.Length - offset >= width)
                {
                    var value = ReadEntry(bytes.AsSpan(offset), width);
                    _ = await Display(D.IndexEntry, I(++count), Number(value));
                    offset += width;
                }
            }
        }

        return await Display(D.IndexEnd);
    }

    private async ValueTask<TupleTerm> ReadSize(Term name)
    {
        var file = await Extension(name, D.Size);
        if (await File(F.ReadFile, file) is TupleTerm { Items: [Atom { Name: K.Ok }, BitString bytes] })
        {
            if (bytes.ByteLength == 1 + H.Wide + H.Word && bytes.ByteSpan[0] == H.Version)
                return T(T(Number(ReadEntry(bytes.ByteSpan[1..], H.Wide)), Number(ReadEntry(bytes.ByteSpan[(1 + H.Wide)..], H.Word))),
                    I(H.Version));
            if (bytes.ByteLength == H.Word + H.Word)
                return T(T(Number(ReadEntry(bytes.ByteSpan, H.Word)), Number(ReadEntry(bytes.ByteSpan[H.Word..], H.Word))),
                    I(H.OldVersion));
        }

        return T(T(I(0), I(0)), I(H.Version));
    }

    private static void WriteEntry(Span<byte> target, BigInteger value, int width)
    {
        if (width == H.Wide) BinaryPrimitives.WriteUInt64BigEndian(target, (ulong)(value & ulong.MaxValue));
        else BinaryPrimitives.WriteUInt32BigEndian(target, (uint)(value & uint.MaxValue));
    }

    private async ValueTask WriteSize(
        Term mode,
        Term name,
        BigInteger bytes,
        BigInteger files,
        Term version
    )
    {
        if (mode is Atom { Name: D.ReadOnly }) return;
        var file = await Extension(name, D.Size);
        bool wide = version.Equals(I(H.Version));
        var data = new byte[wide ? 1 + H.Wide + H.Word : H.Word + H.Word];
        if (wide) data[0] = H.Version;
        WriteEntry(data.AsSpan(wide ? 1 : 0), bytes, wide ? H.Wide : H.Word);
        WriteEntry(data.AsSpan(data.Length - H.Word), files, H.Word);
        var reply = await File(F.WriteFile, file, new BitString(data));
        if (!IsOk(reply)) throw Throw(FileError(file, reply));
    }
}
