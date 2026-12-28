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
    private async ValueTask<(BigInteger Current, BigInteger Offset)> Start(DiskLogWrap handle, Term position)
    {
        if (position is TupleTerm { Items: [Integer current, Integer offset] }) return (current.Value, offset.Value);
        if (!position.Equals(I(0))) throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var number = Increment(handle.Current, handle.MaxFiles, 1);
        while (number != handle.Current)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var file = await Extension(handle.Name, Number(number));
            if (!IsError(await File(D.ReadInfo, file))) break;
            number = Increment(number, handle.MaxFiles, 1);
        }

        return (number, 0);
    }

    private async ValueTask<Term> Step(DiskLogWrap handle, Term at, BigInteger step)
    {
        var (current, _) = await Start(handle, at);
        var next = Number(Increment(current, handle.MaxFiles, step));
        var file = await Extension(handle.Name, next);

        return IsError(await File(D.ReadInfo, file)) ? Error(A(D.End)) : Success(Continuation(T(next, I(0)), Empty));
    }

    private Term FilePosition(Term reply, BigInteger number)
    {
        if (reply is not TupleTerm
            {
                Items: [TupleTerm { Items: [Atom { Name: D.Continuation }, _, var pos, var pending] },
            var items, ..]
            } chunk) return reply;
        var next = Continuation(T(Number(number), pos), pending);

        return chunk.Items.Count == 2 ? T(next, items) : T(next, items, chunk.Items[2]);
    }

    private async ValueTask<Term> WrapChunk(
        DiskLogWrap handle,
        Term at,
        Term pending,
        BigInteger count,
        bool readOnly
    )
    {
        var (number, offset) = await Start(handle, at);
        while (number != handle.Current)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var file = await Extension(handle.Name, Number(number));
            Term opened;
            try
            {
                opened = await Open(
                    file,
                    A(K.True),
                    A(D.ReadOnly),
                    A(D.None),
                    true
                );
            }
            catch (ErlangException error)
            {
                opened = Caught(error);
            }
            if (IsError(opened)) await Report(D.Missing, file);
            else
            {
                if (Matched(opened) is not TupleTerm { Items: [_, var state, _, _] }) throw Choice(opened);
                var buffer = DiskLogBuffer.Read(state);
                try
                {
                    var (_, reply) = await ReadChunk(
                        buffer,
                        file,
                        offset,
                        pending,
                        count,
                        readOnly
                    );
                    if (reply is not Atom { Name: K.Eof }) return T(handle.Encode(), FilePosition(reply, number));
                }
                finally
                {
                    _ = await File(F.Close, buffer.Descriptor);
                }
            }
            number = Increment(number, handle.MaxFiles, 1);
            offset = 0;
            pending = Empty;
        }
        var (next, result) = await ReadChunk(
            handle.Buffer,
            handle.File,
            offset,
            pending,
            count,
            readOnly
        );

        return T((handle with { Buffer = next }).Encode(), FilePosition(result, number));
    }
}
