// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using D = Erlang.DiskLogStorageNames;
using H = Erlang.DiskLogLayout;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogStorage
{
    private async ValueTask<(Term Status, DiskLogWrap Next, BigInteger Lost)> Advance(
        DiskLogWrap handle, Term head, bool internalFormat)
    {
        DiskLogWrap next;
        BigInteger lost;
        try
        {
            var (current, limit) = await NextWrap(handle);
            var name = await Extension(handle.Name, Number(current));
            var opened = await Open(
                name,
                A(F.Truncate),
                A(K.ReadWrite),
                head,
                internalFormat
            );
            if (Matched(opened) is not TupleTerm { Items: [_, var fd, TupleTerm { Items: [var items, var first] }, _] })
                throw Match(opened);
            var buffer = DiskLogBuffer.Read(fd);
            try
            {
                lost = await WriteIndex(
                    A(K.ReadWrite),
                    handle.Name,
                    current,
                    handle.Current,
                    handle.Items
                );
            }
            catch
            {
                _ = await CloseCaught(buffer, name, internalFormat);
                throw;
            }
            next = handle with
            {
                Buffer = buffer,
                Current = current,
                File = name,
                Items = Value(items),
                PreviousItems = handle.PreviousItems + handle.Items,
                MaxFiles = limit,
                First = Value(first),
                Bytes = Value(first),
                Full = handle.Full + 1
            };
        }
        catch (ErlangException error)
        {
            return (Caught(error), handle, 0);
        }
        var status = await CloseCaught(handle.Buffer, handle.File, internalFormat);

        return (status, next, lost);
    }

    private async ValueTask<Term> LogWrap(
        DiskLogWrap handle,
        Term values,
        Term head,
        bool internalFormat
    )
    {
        var wraps = new List<Term>();
        BigInteger total = 0;
        BigInteger removed = 0;
        while (values is not Nil)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var (data, rest, length, count) = await Split(
                handle.Bytes,
                handle.MaxBytes,
                handle.First,
                values,
                internalFormat
            );
            if (data is Nil)
            {
                var (status, next, lost) = await Advance(handle, head, internalFormat);
                if (!ReferenceEquals(next, handle)) total += next.Items;
                removed += lost;
                if (!IsOk(status)) return T(
                    A(K.Error),
                    status,
                    next.Encode(),
                    Number(total),
                    Number(removed)
                );
                wraps.Add(Number(lost));
                handle = next;
                continue;
            }
            var (result, buffer) = await Append(
                handle.Buffer,
                handle.File,
                data,
                length
            );
            if (!IsOk(result))
                return T(
                    A(K.Error),
                    result,
                    (handle with { Buffer = buffer }).Encode(),
                    Number(total),
                    Number(removed)
                );
            handle = handle with { Bytes = handle.Bytes + length, Items = handle.Items + count, Buffer = buffer };
            total += count;
            values = rest;
        }

        return wraps.Count == 0 ? T(Ok, handle.Encode(), Number(total))
            : T(
                Ok,
                handle.Encode(),
                Number(total),
                Number(removed),
                Cons.From(wraps)
            );
    }

    private async ValueTask<Term> Remove(
        Term type,
        Term name,
        BigInteger index,
        BigInteger last
    )
    {
        Term? failure = null;
        while (index <= last)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var file = type switch
            {
                Atom { Name: D.Wrap } => await Extension(name, Number(index)),
                Atom { Name: D.Rotate } => await Archive(name, index),
                _ => throw Choice(type)
            };
            var result = await File(F.Delete, file);
            if (!IsOk(result) && result is not TupleTerm { Items: [Atom { Name: K.Error }, Atom { Name: D.NoEntry }] })
                failure = FileError(file, result);
            index++;
        }
        if (failure != null) throw Throw(failure);

        return Ok;
    }
}
