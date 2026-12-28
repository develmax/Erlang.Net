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
    private static Atom HeaderKind(BitString bytes)
    {
        var data = bytes.ByteSpan;
        if (data.Length != H.FilePrefix || !data.StartsWith(H.LogMagic)) return A(D.No);
        var marker = data[H.LogMagic.Length..];
        if (marker.SequenceEqual(H.Closed)) return A(D.Yes);

        return A(marker.SequenceEqual(H.Opened) ? D.YesOpen : D.No);
    }

    private async ValueTask<(Term Bytes, BigInteger Size)> Format(Term values)
    {
        Term result = Empty;
        BigInteger size = 0;
        while (values is Cons cell)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var entry = await Entry(cell.Head);
            size += H.EntryPrefix + DataLength(cell.Head);
            result = new Cons(result, entry);
            values = cell.Tail;
        }
        if (values is not Nil) throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return (result, size);
    }

    private static int DataLength(Term value)
        => value is BitString bytes ? bytes.ByteLength : throw new ErlangException(ErlangErrorReasons.BadArgument);

    private static BitString Word(uint size)
    {
        Span<byte> data = stackalloc byte[H.Word];
        BinaryPrimitives.WriteUInt32BigEndian(data, size);

        return new BitString(data);
    }

    private async ValueTask<Term> Entry(Term value)
    {
        int size = DataLength(value);
        var encoded = Word((uint)size);
        // Version 2(a) stores a checksum of the four size bytes on large entries.
        // OTP excludes these sixteen bytes from the logical byte count.
        var tail = size < H.CheckedEntry ? value : new Cons(await Runtime(D.Checksum, encoded), value);

        return new Cons(encoded, new Cons(Word(H.Magic), tail));
    }

    private async ValueTask<bool> ValidSize(byte[] data, int offset)
    {
        if (data.Length - offset < H.EntryPrefix + H.DigestLength) return false;
        var size = new BitString(data.AsSpan(offset, H.Word));
        var digest = (BitString)await Runtime(D.Checksum, size);

        return data.AsSpan(offset + H.EntryPrefix, H.DigestLength).SequenceEqual(digest.ByteSpan);
    }

    private async ValueTask<(Term Bytes, Term Remaining, BigInteger Size, int Count)> Split(
        BigInteger current,
        BigInteger limit,
        BigInteger first,
        Term values,
        bool internalFormat
    )
    {
        BigInteger size = 0;
        Term result = Empty;
        int count = 0;
        while (values is Cons cell)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            int length = DataLength(cell.Head) + (internalFormat ? H.EntryPrefix : 0);
            bool fits = size + length <= limit - current;
            if (!fits && (current != first || result is not Nil)) return (result, values, size, count);
            var item = internalFormat ? await Entry(cell.Head) : cell.Head;
            // OTP allows a first oversized item so the next file can make progress.
            if (!fits) return (Term.List(item), cell.Tail, size + length, count + 1);
            result = new Cons(result, item);
            count++;
            size += length;
            values = cell.Tail;
        }
        if (values is not Nil) throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return (result, Empty, size, count);
    }

    private async ValueTask<Term> Header(Term head, bool internalFormat)
    {
        if (head is Atom { Name: D.None } or TupleTerm { Items: [Atom { Name: K.Ok }, _] }) return head;
        if (head is not TupleTerm { Items: [var module, var function, Cons or Nil] } mfa)
            return Failure(D.InvalidHeader, head);
        Term result;
        try
        {
            result = await Runtime(
                D.Apply,
                module,
                function,
                mfa.Items[2]
            );
        }
        catch (ErlangException failure)
        {
            result = Caught(failure);
        }
        if (result is TupleTerm { Items: [Atom { Name: K.Ok }, var value] })
        {
            if (internalFormat) return Success(await Runtime(D.Serialize, value));
            if (value is BitString { IsBinary: true }) return result;
            try
            {
                return Success(await Runtime(D.ListToBinary, value));
            }
            catch (ErlangException)
            {
                return Failure(D.InvalidHeader, T(head, result));
            }
        }
        if (result is TupleTerm { Items: [Atom { Name: D.Exit }, var reason] }) result = reason;

        return Failure(D.InvalidHeader, T(head, result));
    }
}
