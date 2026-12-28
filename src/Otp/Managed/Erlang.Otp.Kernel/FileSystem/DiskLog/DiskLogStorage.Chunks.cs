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
    private Term Continuation(Term position, Term pending)
        => T(
            A(D.Continuation),
            context.Self,
            position,
            pending
        );

    private async ValueTask<Term> Chunk(
        Term descriptor,
        Term name,
        Term at,
        Term pending,
        Term count,
        bool readOnly
    )
    {
        bool direct = readOnly && !DiskLogBuffer.IsBuffer(descriptor);
        var buffer = direct ? new DiskLogBuffer(descriptor) : DiskLogBuffer.Read(descriptor);
        var (next, result) = await ReadChunk(
            buffer,
            name,
            Value(at),
            pending,
            Value(count),
            readOnly
        );

        return direct ? result : T(next.Encode(), result);
    }

    private async ValueTask<(DiskLogBuffer Buffer, Term Result)> ReadChunk(
        DiskLogBuffer buffer,
        Term name,
        BigInteger position,
        Term pending,
        BigInteger count,
        bool readOnly
    )
    {
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            BitString bytes;
            if (pending is BitString { IsBinary: true } data)
            {
                if (data.ByteLength < H.EntryPrefix) throw Match(A(D.False));
                bytes = data;
            }
            else
            {
                var requested = pending is Nil ? BigInteger.Zero : Value(pending);
                var (status, flushed) = await WriteCache(buffer, name);
                buffer = flushed;
                Term reply = IsOk(status)
                    ? await ReadWindow(buffer.Descriptor, position + H.FilePrefix, BigInteger.Max(requested, H.ChunkBytes))
                    : status;
                if (IsOk(status) && IsError(reply)) reply = FileError(name, reply);
                if (!readOnly)
                {
                    var (end, next) = await Position(buffer, name, A(K.Eof));
                    buffer = next;
                    if (IsError(end)) return (buffer, end);
                }
                if (reply is Atom { Name: K.Eof } && pending is Integer && !readOnly)
                    return (buffer, Failure(D.Corrupt, name));
                if (reply is not TupleTerm { Items: [Atom { Name: K.Ok }, BitString block] }) return (buffer, reply);
                position += block.ByteLength;
                if (block.ByteLength < H.EntryPrefix || block.ByteLength < requested)
                {
                    if (!readOnly) return (buffer, Failure(D.Corrupt, name));
                    int bad = block.ByteLength < H.EntryPrefix ? block.ByteLength : block.ByteLength - H.EntryPrefix;

                    return (buffer, T(Continuation(Number(position), Empty), Empty, I(bad)));
                }
                bytes = block;
            }
            var parsed = await ParseChunk(
                bytes.ToArray(),
                position,
                count,
                readOnly
            );
            if (parsed == null) return (buffer, Failure(D.Corrupt, name));
            var (nextPos, rest, items, discarded) = parsed.Value;
            if (items is Nil && discarded == 0)
            {
                position = nextPos;
                pending = rest;
                continue;
            }
            var continuation = Continuation(Number(nextPos), rest);

            return (buffer, readOnly ? T(continuation, items, I(discarded)) : T(continuation, items));
        }
    }

    // Never size an allocation from the file's unverified 32-bit length.
    // A large read grows only after the selected descriptor supplies actual bytes.
    private async ValueTask<Term> ReadWindow(Term descriptor, BigInteger? position, BigInteger requested)
    {
        using var collected = new MemoryStream();
        while (collected.Length < requested)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            int length = (int)BigInteger.Min(H.ChunkBytes, requested - collected.Length);
            Term reply = position == null ? await File(F.Read, descriptor, I(length))
                : await File(
                    F.Pread,
                    descriptor,
                    Number(position.Value + collected.Length),
                    I(length)
                );
            if (reply is Atom { Name: K.Eof } && collected.Length > 0) break;
            if (reply is not TupleTerm { Items: [Atom { Name: K.Ok }, BitString bytes] }) return reply;
            if (collected.Length == 0 && (length == requested || bytes.ByteLength < length)) return reply;
            if (collected.Length + bytes.ByteLength > DiskLogLimits.BinaryBytes)
                throw new ErlangException(ErlangErrorReasons.SystemLimit);
            bytes.WriteTo(collected);
            if (bytes.ByteLength < length) break;
        }

        return Success(BitString.FromOwnedBytes(collected.ToArray()));
    }

    private async ValueTask<(BigInteger Position, Term Pending, Term Items, int Discarded)?> ParseChunk(
        byte[] data,
        BigInteger position,
        BigInteger count,
        bool readOnly
    )
    {
        int offset = 0;
        int discarded = 0;
        Term items = Empty;
        while (data.Length - offset >= H.EntryPrefix)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (count.IsZero) return (position, new BitString(data.AsSpan(offset)), items, discarded);
            uint size = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset));
            uint magic = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + H.Word));
            int remaining = data.Length - offset;
            int available = remaining - H.EntryPrefix;
            if (magic == H.Magic && size >= H.CheckedEntry)
            {
                if (await ValidSize(data, offset))
                {
                    if (available - H.DigestLength == size)
                    {
                        items = new Cons(new BitString(data.AsSpan(offset + H.EntryPrefix + H.DigestLength)), items);

                        return (position, Empty, items, discarded);
                    }

                    return (position - remaining, I((long)size + H.EntryPrefix + H.DigestLength), items, discarded);
                }
                if (!readOnly && available >= H.DigestLength) return null;
                if (available <= H.DigestLength) return (position - remaining, Empty, items, discarded);
                offset += H.EntryPrefix + H.DigestLength + 1;
                discarded++;
            }
            else if (magic is H.Magic or H.OldMagic)
            {
                if (size > available) return (position - remaining, I((long)size + H.EntryPrefix), items, discarded);
                items = new Cons(new BitString(data.AsSpan(offset + H.EntryPrefix, (int)size)), items);
                offset += H.EntryPrefix + (int)size;
            }
            else
            {
                if (!readOnly) return null;
                offset++;
                discarded++;
            }
            count--;
        }

        return (position - (data.Length - offset), Empty, items, discarded);
    }
}
