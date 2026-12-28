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
    private static BigInteger Maximum(Term value, bool old = false)
        => value is TupleTerm { Items: [var next, var previous] } ? Value(old ? previous : next) : Value(value);

    private static Term Size(BigInteger bytes, Term files) => T(Number(bytes), Number(Maximum(files)));

    private static (BigInteger Bytes, BigInteger Files) SizeValue(Term value)
        => value is TupleTerm { Items: [Integer bytes, Integer files] }
            ? (bytes.Value, files.Value) : throw new ErlangException(ErlangErrorReasons.FunctionClause);

    private async ValueTask<Term> WrapOperation(string function, DiskLogWrap handle, IReadOnlyList<Term> args)
    {
        switch (function)
        {
            case D.GetWrapSize:
                return Size(handle.MaxBytes, handle.MaxFiles);
            case D.ChangeSizeWrap:
                return await ResizeWrap(handle, args[1], args[2]);
            case D.MfWriteCache:
            case D.MfSync:
                {
                    var (status, next) = await Flush(handle.Buffer, handle.Name, function == D.MfSync);

                    return T(status, (handle with { Buffer = next }).Encode());
                }
            case D.MfIntInc:
            case D.MfExtInc:
                {
                    var (error, next, lost) = await Advance(handle, args[1], function == D.MfIntInc);

                    return IsOk(error) ? T(Ok, next.Encode(), Number(lost)) : T(A(K.Error), error, next.Encode());
                }
            case D.MfIntLog:
            case D.MfExtLog:
                return await LogWrap(
                    handle,
                    args[1],
                    args[2],
                    function == D.MfIntLog
                );
            case D.MfIntChunk:
            case D.MfIntChunkReadOnly:
                return await WrapChunk(
                    handle,
                    args[1],
                    args[2],
                    Value(args[3]),
                    function == D.MfIntChunkReadOnly
                );
            case D.MfIntChunkStep:
                return await Step(handle, args[1], Value(args[2]));
            case D.MfIntClose:
            case D.MfExtClose:
                {
                    var status = function == D.MfIntClose
                        ? await Close(handle.Buffer, handle.File, args[1])
                        : await CloseCaught(handle.Buffer, handle.Name, false);
                    _ = await WriteIndex(
                        args[1],
                        handle.Name,
                        handle.Current,
                        handle.Current,
                        handle.Items
                    );

                    return status;
                }
            default:
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
    }

    private async ValueTask<Term> OpenWrap(IReadOnlyList<Term> args, bool internalFormat)
    {
        Term name = args[0], repair = args[3], mode = args[4];
        BigInteger bytes = Value(args[1]), files = Value(args[2]);
        var index = EmptyIndex;
        if (repair is Atom { Name: F.Truncate })
        {
            _ = await Remove(
                A(D.Wrap),
                name,
                2,
                files
            );
            _ = await File(F.Delete, await Extension(name, D.Index));
        }
        else index = await ReadIndex(name);
        await WriteSize(
            mode,
            name,
            bytes,
            files,
            args[6]
        );
        var maximum = index.Count > files ? T(args[2], I(index.Count)) : args[2];
        var file = await Extension(name, Number(index.Current));
        var opened = await Open(
            file,
            repair,
            mode,
            args[5],
            internalFormat
        );
        BigInteger lost;
        try
        {
            lost = await WriteIndex(
                mode,
                name,
                index.Current,
                0,
                0
            );
        }
        catch
        {
            // No handle was returned for this freshly opened descriptor.
            var state = opened is TupleTerm { Items: [Atom { Name: D.Repaired }, var repairedBuffer, ..] }
                ? repairedBuffer : ((TupleTerm)Matched(opened)).Items[1];
            _ = await File(F.Close, DiskLogBuffer.Read(state).Descriptor);
            throw;
        }
        if (opened is TupleTerm { Items: [Atom { Name: D.Repaired }, var recovered, Integer total, var bad, var length] })
        {
            var repaired = new DiskLogWrap(
                name,
                bytes,
                maximum,
                Value(length),
                index.Current,
                DiskLogBuffer.Read(recovered),
                file,
                total.Value,
                -total.Value,
                0,
                0,
                0
            );

            return T(
                A(D.Repaired),
                repaired.Encode(),
                total,
                bad,
                Number(index.Other + total.Value)
            );
        }
        if (Matched(opened) is not TupleTerm { Items: [_, var buffer, TupleTerm { Items: [var count, var first] }, var size] })
            throw Match(opened);
        var items = index.Items + Value(count) - lost;
        var handle = new DiskLogWrap(
            name,
            bytes,
            maximum,
            Value(size),
            index.Current,
            DiskLogBuffer.Read(buffer),
            file,
            items,
            -index.Items,
            Value(first),
            0,
            0
        );

        return T(Ok, handle.Encode(), Number(index.Other + items));
    }

    private async ValueTask<Term> ResizeWrap(DiskLogWrap handle, Term size, Term version)
    {
        var (bytes, files) = SizeValue(size);
        var current = Maximum(handle.MaxFiles);
        var largest = BigInteger.Max(current, Maximum(handle.MaxFiles, true));
        await WriteSize(
            A(K.ReadWrite),
            handle.Name,
            bytes,
            files,
            version
        );
        if (files > largest) _ = await Remove(
            A(D.Wrap),
            handle.Name,
            current + 1,
            files
        );
        Term next = files < largest ? T(Number(files), Number(largest)) : Number(files);

        return Success((handle with { MaxBytes = bytes, MaxFiles = next }).Encode());
    }

    private static BigInteger Increment(BigInteger current, Term maximum, BigInteger step)
    {
        var limit = Maximum(maximum, true);
        if (limit.IsZero) throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        var item = (current + step) % limit;

        return item > 0 ? item : item + limit;
    }

    private async ValueTask<(BigInteger Current, Term Maximum)> NextWrap(DiskLogWrap handle)
    {
        var limit = Maximum(handle.MaxFiles);
        if (handle.MaxFiles is TupleTerm && handle.Current >= limit)
        {
            _ = await Remove(
                A(D.Wrap),
                handle.Name,
                handle.Current + 1,
                Maximum(handle.MaxFiles, true)
            );
            if (handle.Current > limit) return (1, T(Number(limit), Number(handle.Current)));
            await TruncateIndex(handle.Name, limit);

            return (1, Number(limit));
        }

        return (Increment(handle.Current, Number(limit), 1), handle.MaxFiles);
    }
}
