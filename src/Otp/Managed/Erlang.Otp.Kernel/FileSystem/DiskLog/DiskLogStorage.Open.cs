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
    private async ValueTask<Term> Open(
        Term name,
        Term repair,
        Term mode,
        Term head,
        bool internalFormat
    )
    {
        bool writable = mode is Atom { Name: K.ReadWrite };
        if (writable && repair is Atom { Name: F.Truncate }) return await Create(name, head, internalFormat);
        if (!internalFormat && writable)
        {
            var info = await File(D.ReadInfo, name);

            return IsError(info) ? await Create(name, head, false) : await Existing(await OpenRequired(name), name);
        }
        var opened = await OpenRead(name);
        if (IsError(opened))
        {
            if (writable) return await Create(name, head, internalFormat);

            throw Throw(FileError(name, opened));
        }
        var descriptor = Matched(opened);
        if (!internalFormat) return await Existing(descriptor, name);
        var response = await Checked(descriptor, name, await File(F.Read, descriptor, I(H.FilePrefix)));
        var kind = response is TupleTerm { Items: [Atom { Name: K.Ok }, BitString bytes] } ? HeaderKind(bytes) : A(D.No);
        if (kind.Name == D.No)
        {
            _ = await File(F.Close, descriptor);

            throw Throw(Failure(D.NotLog, name));
        }
        if (!writable) return await Existing(descriptor, name);
        if (kind.Name == D.YesOpen)
        {
            if (repair is Atom { Name: K.True }) return await Repair(descriptor, name);
            _ = await File(F.Close, descriptor);
            if (repair is Atom { Name: D.False }) throw Throw(Failure(D.NeedRepair, name));

            throw Choice(kind);
        }
        var closed = await File(F.Close, descriptor);
        if (!IsOk(closed)) throw Throw(FileError(name, closed));
        var updated = await OpenRequired(name);
        await Mark(updated, name, true);

        return await Existing(updated, name);
    }

    private async ValueTask<Term> Existing(Term descriptor, Term name)
    {
        var end = await Seek(descriptor, name, A(K.Eof));

        return Success(T(
            A(D.Existed),
            new DiskLogBuffer(descriptor).Encode(),
            T(I(0), I(0)),
            Number(end)
        ));
    }

    private async ValueTask<Term> Create(Term name, Term head, bool internalFormat)
    {
        var descriptor = await OpenRequired(name, !internalFormat);
        if (internalFormat)
        {
            await TruncateAt(descriptor, name, A(D.Begin));
            await CheckedWrite(descriptor, name, Term.List(new BitString(H.LogMagic), new BitString(H.Opened)));
        }
        var (buffer, count, logical, size) = await Initialize(
            descriptor,
            name,
            head,
            internalFormat
        );

        return Success(T(
            A(D.New),
            buffer.Encode(),
            T(I(count), Number(logical)),
            Number(size)
        ));
    }

    private async ValueTask<(DiskLogBuffer Buffer, int Count, BigInteger Logical, BigInteger Size)> Initialize(
        Term descriptor,
        Term name,
        Term head,
        bool internalFormat
    )
    {
        var reply = await Header(head, internalFormat);
        if (IsError(reply))
        {
            _ = await File(F.Close, descriptor);

            throw Throw(reply);
        }
        int count = 0;
        BigInteger logical = internalFormat ? H.FilePrefix : 0;
        if (reply is not Atom { Name: D.None })
        {
            var data = Matched(reply);
            if (internalFormat)
            {
                var (bytes, length) = await Format(Term.List(data));
                logical += length;
                data = bytes;
            }
            else logical = DataLength(data);
            count++;
            await CheckedWrite(descriptor, name, data);
        }
        var size = await Seek(descriptor, name, A(D.Current));

        return (new DiskLogBuffer(descriptor), count, logical, size);
    }

    private async ValueTask<BigInteger> FileSize(Term name)
    {
        var info = Matched(await File(D.ReadInfo, name));

        return info is TupleTerm record ? Value(record.Items[H.SizeSlot]) : throw Match(info);
    }

    private ValueTask<Term> Extension(Term name, Term extension)
        => Call(ListModuleNames.Module, D.Concat, Term.List(name, Term.String(D.Dot), extension));

    private ValueTask<Term> Extension(Term name, string extension) => Extension(name, Term.String(extension));
}
