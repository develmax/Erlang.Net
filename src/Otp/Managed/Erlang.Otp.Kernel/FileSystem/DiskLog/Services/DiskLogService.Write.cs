// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private async ValueTask<Term> Log(DiskLogEntry log, Term binaries, Term size)
    {
        if (log.IsHalt)
        {
            var halt = DiskLogHalt.Read(log.Extra);
            var (encoded, length) = await Frame(log, binaries, size);
            Term full = Get(S.IsFull);
            if (full is Atom { Name: K.True }) return Full(log, I(0));
            if (!full.Equals(Undefined)) throw Choice(full);
            if (halt.Size is Atom { Name: K.Infinity } || Value(halt.Bytes) + Value(length) <= Value(halt.Size))
                return await HaltWrite(
                    log,
                    halt,
                    binaries,
                    encoded,
                    length
                );

            return await PartialWrite(log, binaries);
        }
        if (!log.IsWrap && log.Type is not Atom { Name: D.Rotate }) throw Clause();
        string operation = log.IsWrap ? log.External ? D.MfExtLog : D.MfIntLog : D.RotateExtLog;
        var result = await Store(
            operation,
            log.Extra,
            binaries,
            log.Head
        );
        switch (result)
        {
            case TupleTerm { Items: [Atom { Name: K.Ok }, var handle, var rows] }:
                Save(log with { Extra = handle });

                return rows;
            case TupleTerm { Items: [Atom { Name: K.Ok }, var handle, var rows, var missing, var wraps] } when log.IsWrap:
                foreach (var value in Cons.Items(wraps)) await Notify(T(A(D.Wrap), value));
                Save(log with { Extra = handle });

                return Number(Value(rows) - Value(missing));
            case TupleTerm { Items: [Atom { Name: K.Error }, var error, var handle, var rows, var missing] } when log.IsWrap:
                Save(log with { Extra = handle });

                return T(A(K.Error), error, Number(Value(rows) - Value(missing)));
            default:
                throw log.IsWrap ? Choice(result) : Match(result);
        }
    }

    private static Term Full(DiskLogEntry log, Term count) => T(A(K.Error), Failure(S.Full, log.Name), count);

    private async ValueTask<(Term Bytes, Term Size)> Frame(DiskLogEntry log, Term input, Term size)
    {
        if (!log.External) return Pair(await Store(D.Logl, input));

        return (input, size.Equals(Undefined) ? await Runtime(K.IolistSize, input) : size);
    }

    private async ValueTask<Term> PartialWrite(DiskLogEntry log, Term binaries)
    {
        BigInteger written = 0;
        while (binaries is Cons cell)
        {
            var item = Term.List(cell.Head);
            var (bytes, length) = await Frame(log, item, Undefined);
            var halt = DiskLogHalt.Read(log.Extra);
            if (Value(halt.Bytes) + Value(length) > Value(halt.Size)) break;
            var result = await HaltWrite(
                log,
                halt,
                item,
                bytes,
                length
            );
            if (result is not Integer count) return result;
            written += count.Value;
            binaries = cell.Tail;
            log = Current;
        }
        context.Dictionary[A(S.IsFull)] = A(K.True);
        await Notify(A(S.Full));

        return Full(log, Number(written));
    }

    private async ValueTask<Term> HaltWrite(
        DiskLogEntry log,
        DiskLogHalt halt,
        Term input,
        Term bytes,
        Term size
    )
    {
        var (result, buffer) = Pair(await Store(
            D.Fwrite,
            halt.Buffer,
            log.File,
            bytes,
            size
        ));
        Term position = IsOk(result) ? Number(Value(halt.Bytes) + Value(size)) : halt.Bytes;
        Save(log with { Extra = (halt with { Buffer = buffer, Bytes = position }).Encode() });

        return IsOk(result) ? await Runtime(S.Length, input) : T(A(K.Error), result, I(0));
    }

    private async ValueTask Notify(Term note)
    {
        var log = Current;
        Term message = T(
            A(N.Log),
            await Runtime(N.Node),
            log.Name,
            note
        );
        foreach (var item in Cons.Items(log.Owners))
            if (item is TupleTerm { Items: [var pid, Atom { Name: K.True }] })
                _ = await Runtime(K.Send, pid, message);
    }

    private async ValueTask<Term> Chunk(
        DiskLogEntry log,
        Term position,
        Term buffer,
        Term count
    )
    {
        if (log.Layout is Atom { Name: S.HaltInternal })
        {
            var halt = DiskLogHalt.Read(log.Extra);
            var (fresh, result) = Pair(await Store(
                log.ReadOnly ? D.ChunkReadOnly : D.Chunk,
                halt.Buffer,
                log.File,
                position,
                buffer,
                count
            ));
            Save(log with { Extra = (halt with { Buffer = fresh }).Encode() });

            return result;
        }
        if (log.Layout is not Atom { Name: S.WrapInternal }) return Failure(S.FormatExternal, log.Name);
        var (updated, status) = Pair(await Store(
            log.ReadOnly ? D.MfIntChunkReadOnly : D.MfIntChunk,
            log.Extra,
            position,
            buffer,
            count
        ));
        Save(log with { Extra = updated });

        return status;
    }
}
