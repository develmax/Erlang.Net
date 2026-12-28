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
    private async ValueTask<Term> FileOperation(string function, DiskLogBuffer buffer, IReadOnlyList<Term> args)
    {
        var name = args[1];
        switch (function)
        {
            case D.Close:
                if (args[2] is not Atom { Name: D.ReadOnly or K.ReadWrite }
                    || args[2] is Atom { Name: D.ReadOnly } && buffer.Pending is not Nil)
                    throw new ErlangException(ErlangErrorReasons.FunctionClause);

                return await Close(buffer, name, args[2]);
            case D.Fclose:
                return await CloseExternal(buffer, name);
            case D.Position:
                {
                    var (result, next) = await Position(buffer, name, args[2]);

                    return IsError(result) ? T(result, next.Encode()) : T(Ok, next.Encode(), result);
                }
            case D.TruncateAt:
            case D.Truncate:
                {
                    var pos = function == D.Truncate ? I(H.FilePrefix) : args[2];
                    var (result, next) = await Position(buffer, name, pos);
                    if (IsError(result)) return T(result, next.Encode());
                    var truncated = await File(F.Truncate, next.Descriptor);
                    if (!IsOk(truncated)) return T(FileError(name, truncated), next.Encode());
                    if (function == D.Truncate && args[2] is not Atom { Name: D.None })
                    {
                        var (bytes, size) = await Format(Term.List(Matched(args[2])));
                        var (written, final) = await Append(
                            next,
                            name,
                            bytes,
                            size
                        );

                        return T(written, final.Encode());
                    }

                    return Success(next.Encode());
                }
            case D.Fwrite:
                {
                    var (status, next) = await Append(
                        buffer,
                        name,
                        args[2],
                        Value(args[3])
                    );

                    return T(status, next.Encode());
                }
            case D.Sync:
            case D.WriteCache:
                {
                    var (status, next) = await Flush(buffer, name, function == D.Sync);

                    return T(status, next.Encode());
                }
            default:
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
    }

    private async ValueTask<(Term Status, DiskLogBuffer Next)> Flush(DiskLogBuffer buffer, Term name, bool sync)
    {
        if (!sync) context.Dictionary.Remove(A(D.Timer));
        var (result, next) = await WriteCache(buffer, name);
        if (!sync || !IsOk(result)) return (result, next);
        var synced = await File(F.Sync, buffer.Descriptor);

        return (IsOk(synced) ? Ok : FileError(name, synced), next);
    }

    private async ValueTask<(Term Status, DiskLogBuffer Next)> Append(
        DiskLogBuffer buffer,
        Term name,
        Term bytes,
        BigInteger size
    )
    {
        if (size.IsZero) return (Ok, buffer);
        var next = buffer with
        {
            Size = buffer.Size + size,
            Pending = buffer.Pending is Nil ? bytes : new Cons(buffer.Pending, bytes)
        };
        if (next.Size > H.WriteBuffer) return await WriteCache(next, name);
        if (buffer.Pending is Nil)
        {
            var key = A(D.Timer);
            if (!context.Dictionary.TryGetValue(key, out Term? active) || active is not Atom { Name: K.True })
            {
                context.Dictionary[key] = A(K.True);
                _ = await Runtime(
                    D.SendAfter,
                    I(H.FlushMilliseconds),
                    context.Self,
                    T(context.Self, A(D.WriteCache))
                );
            }
        }

        return (Ok, next);
    }

    private async ValueTask<(Term Status, DiskLogBuffer Next)> WriteCache(DiskLogBuffer buffer, Term name)
    {
        var result = buffer.Pending is Nil ? Ok : await File(F.Write, buffer.Descriptor, buffer.Pending);

        return (IsOk(result) ? Ok : FileError(name, result), new DiskLogBuffer(buffer.Descriptor));
    }

    private async ValueTask<(Term Result, DiskLogBuffer Next)> Position(DiskLogBuffer buffer, Term name, Term pos)
    {
        var (status, next) = await WriteCache(buffer, name);
        if (!IsOk(status)) return (status, next);
        var result = await File(F.Seek, next.Descriptor, pos);

        return (IsError(result) ? FileError(name, result) : Matched(result), next);
    }

    private async ValueTask<Term> Close(DiskLogBuffer buffer, Term name, Term mode)
    {
        Term result = Ok;
        if (mode is Atom { Name: K.ReadWrite })
        {
            (result, _) = await WriteCache(buffer, name);
            await Mark(buffer.Descriptor, name, false);
        }
        var status = await File(F.Close, buffer.Descriptor);
        if (!IsOk(status)) throw Throw(FileError(name, status));
        if (!IsOk(result)) throw Throw(result);

        return Ok;
    }

    private async ValueTask<Term> CloseExternal(DiskLogBuffer buffer, Term name)
    {
        if (buffer.Pending is not Nil) await CheckedWrite(buffer.Descriptor, name, buffer.Pending);

        return await File(F.Close, buffer.Descriptor);
    }

    private async ValueTask<Term> CloseCaught(DiskLogBuffer buffer, Term name, bool internalFormat)
    {
        try
        {
            return internalFormat ? await Close(buffer, name, A(K.ReadWrite)) : await CloseExternal(buffer, name);
        }
        catch (ErlangException failure)
        {
            return Caught(failure);
        }
    }

    private static Term FileError(Term name, Term result)
        => result is TupleTerm { Items: [Atom { Name: K.Error }, var reason] }
            ? Error(T(A(D.FileError), name, reason)) : throw new ErlangException(ErlangErrorReasons.FunctionClause);

    private async ValueTask<Term> Checked(Term descriptor, Term name, Term result)
    {
        if (!IsError(result)) return result;
        _ = await File(F.Close, descriptor);

        throw Throw(FileError(name, result));
    }

    private async ValueTask CheckedWrite(Term descriptor, Term name, Term data)
        => _ = await Checked(descriptor, name, await File(F.Write, descriptor, data));

    private async ValueTask<BigInteger> Seek(Term descriptor, Term name, Term position)
    {
        var reply = await File(F.Seek, descriptor, position);

        return Value(Matched(await Checked(descriptor, name, reply)));
    }

    private async ValueTask Mark(Term descriptor, Term name, bool open)
    {
        _ = await Seek(descriptor, name, I(H.LogMagic.Length));
        await CheckedWrite(descriptor, name, open ? new BitString(H.Opened) : new BitString(H.Closed));
    }

    private async ValueTask TruncateAt(Term descriptor, Term name, Term position)
    {
        _ = await Seek(descriptor, name, position);
        _ = await Checked(descriptor, name, await File(F.Truncate, descriptor));
    }

    private ValueTask<Term> OpenRead(Term name)
        => File(F.Open, name, Term.List(A(K.Raw), A(K.Binary), A(K.Read)));

    private ValueTask<Term> OpenUpdate(Term name, bool truncate = false)
        => File(F.Open, name, truncate
            ? Term.List(A(K.Raw), A(K.Binary), A(K.Write))
            : Term.List(
                A(K.Raw),
                A(K.Binary),
                A(K.Read),
                A(K.Write)
            ));

    private async ValueTask<Term> OpenRequired(Term name, bool truncate = false)
    {
        var result = await OpenUpdate(name, truncate);

        return IsError(result) ? throw Throw(FileError(name, result)) : Matched(result);
    }
}
