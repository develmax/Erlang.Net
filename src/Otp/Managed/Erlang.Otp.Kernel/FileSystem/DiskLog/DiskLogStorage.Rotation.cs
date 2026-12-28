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
    private async ValueTask<Term> RotationOperation(string function, DiskLogRotation handle, IReadOnlyList<Term> args)
    {
        switch (function)
        {
            case D.GetRotateSize:
                return Size(handle.MaxBytes, handle.MaxFiles);
            case D.ChangeSizeRotate:
                {
                    var (bytes, files) = SizeValue(args[1]);
                    var current = Maximum(handle.MaxFiles);
                    if (files != current)
                        _ = await Remove(
                            A(D.Rotate),
                            handle.Name,
                            BigInteger.Min(files, current),
                            BigInteger.Max(files, current)
                        );

                    return Success((handle with { MaxBytes = bytes, MaxFiles = Number(files) }).Encode());
                }
            case D.MfSync:
            case D.RotateWriteCache:
                {
                    var (status, next) = await Flush(handle.Buffer, handle.Name, function == D.MfSync);

                    return T(status, (handle with { Buffer = next }).Encode());
                }
            case D.DoRotate:
                return (await Rotate(handle, args[1])).Encode();
            case D.RotateExtLog:
                return await LogRotation(handle, args[1], args[2]);
            case D.RotateExtClose:
                return await CloseCaught(handle.Buffer, handle.Name, false);
            default:
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
    }

    private ValueTask<Term> EnsureDirectory(Term name)
        => Call(FilelibLibraryNames.Module, D.EnsureDirectory, name);

    private ValueTask<Term> RawInfo(Term name) => File(D.ReadInfo, name, Term.List(A(K.Raw)));

    private async ValueTask<Term> Inode(Term name)
    {
        var info = Matched(await RawInfo(name));

        return info is TupleTerm tuple ? tuple.Items[H.InodeSlot] : throw Match(info);
    }

    private async ValueTask<Term> OpenRotation(Term name, Term size, Term head)
    {
        try
        {
            var created = await EnsureDirectory(name);
            if (!IsOk(created)) return created;
            var opened = await File(F.Open, name, Term.List(
                A(K.Raw),
                A(K.Binary),
                A(K.Read),
                A(D.Append)
            ));
            if (IsError(opened)) return opened;
            var descriptor = Matched(opened);
            try
            {
                var (buffer, _, _, length) = await Initialize(
                    descriptor,
                    name,
                    head,
                    false
                );
                var inode = await Inode(name);
                var (bytes, files) = SizeValue(size);
                var handle = new DiskLogRotation(
                    name,
                    buffer,
                    inode,
                    A(D.Undefined),
                    bytes,
                    Number(files),
                    length,
                    length,
                    A(K.True)
                );
                await UpdateRotation(name, files);

                return Success(handle.Encode());
            }
            catch
            {
                _ = await File(F.Close, descriptor);
                throw;
            }
        }
        catch (ErlangException error)
        {
            return Error(error.Reason);
        }
    }

    private async ValueTask UpdateRotation(Term name, BigInteger limit)
    {
        for (BigInteger index = limit; ; index++)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var file = await Archive(name, index);
            if (await RawInfo(file) is TupleTerm { Items: [Atom { Name: K.Error }, Atom { Name: D.NoEntry }] }) break;
            _ = await File(F.Delete, file);
        }
        for (BigInteger index = 0; index < limit; index++)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var file = await Extension(name, Number(index));
            if (!IsError(await RawInfo(file))) await Compress(file);
        }
    }

    private async ValueTask<DiskLogRotation> Rotate(DiskLogRotation handle, Term head)
    {
        var name = handle.Name;
        _ = await WriteCache(handle.Buffer, name);
        if (IsError(await File(F.Close, handle.Buffer.Descriptor))) _ = await File(F.Close, handle.Buffer.Descriptor);
        _ = await RotateFiles(name, Value(handle.MaxFiles));
        var created = await EnsureDirectory(name);
        if (!IsOk(created)) throw Exit(D.CouldNotCreate, created);
        var opened = await OpenUpdate(name);
        if (IsError(opened)) throw Exit(D.CouldNotReopen, opened);
        var descriptor = Matched(opened);
        try
        {
            var (buffer, _, _, length) = await Initialize(
                descriptor,
                name,
                head,
                false
            );

            return handle with { Buffer = buffer, Inode = await Inode(name), Bytes = length, First = length };
        }
        catch
        {
            _ = await File(F.Close, descriptor);
            throw;
        }
    }

    private async ValueTask<Term> LogRotation(DiskLogRotation handle, Term values, Term head)
    {
        BigInteger total = 0;
        while (values is not Nil)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var (data, rest, length, count) = await Split(
                handle.Bytes,
                handle.MaxBytes,
                handle.First,
                values,
                false
            );
            if (data is Nil)
            {
                handle = await Rotate(handle, head);
                continue;
            }
            var (status, next) = await Append(
                handle.Buffer,
                handle.Name,
                data,
                length
            );
            if (!IsOk(status)) return T(A(K.Error), status, (handle with { Buffer = next }).Encode());
            handle = handle with { Buffer = next, Bytes = handle.Bytes + length };
            values = rest;
            total += count;
        }

        return T(Ok, handle.Encode(), Number(total));
    }
}
