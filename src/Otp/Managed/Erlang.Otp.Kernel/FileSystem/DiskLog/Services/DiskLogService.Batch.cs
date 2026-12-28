// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using K = Erlang.FileProtocol;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    // OTP keeps original request boundaries until all ready writes have been
    // collected. A sync observed in this window covers the combined write.
    private async ValueTask<DiskLogState> Batch(
        DiskLogState state,
        DiskLogEntry log,
        Term from,
        Term input,
        bool sync
    )
    {
        var replies = sync ? Empty : from;
        var syncs = sync ? Term.List(from) : Empty;
        if (!IsOk(state.Cache)) return await CacheError(state, replies);
        var chunks = new List<Term>();
        BigInteger size = 0;

        async ValueTask Append(Term items)
        {
            chunks.Add(items);
            size += Value(await Runtime(K.IolistSize, items));
        }

        if (!sync) await Append(input);
        while (size <= S.GroupLimit)
        {
            Term? message;
            if (state.Messages is Cons queued)
            {
                message = queued.Head;
                state = state with { Messages = queued.Tail };
            }
            else
                message = await context.ReceiveErlangAsync(static item => item, I(0));
            if (message == null) break;
            if (message is TupleTerm { Items: [var sender, Atom { Name: D.Sync }] })
                syncs = new Cons(sender, syncs);
            else if (message is TupleTerm { Items: [Atom { Name: S.Async }, var format, var data] }
                && MayGroup(log, format))
                await Append(data);
            else if (message is TupleTerm { Items: [var caller, TupleTerm { Items: [Atom { Name: S.Log }, var kind, var values] }] }
                && MayGroup(log, kind))
            {
                replies = new Cons(caller, replies);
                await Append(values);
            }
            else
            {
                state = state with { Messages = new Cons(message, state.Messages) };
                break;
            }
        }
        if (chunks.Count != 0)
        {
            var flattened = chunks.Count == 1 ? chunks[0] : Cons.From(chunks.SelectMany(item => Cons.Items(item)));
            var result = await Log(Current, flattened, Number(size));
            switch (result)
            {
                case Integer written:
                    await Replies(replies, Ok);
                    state = await Status(state with { Count = Number(Value(state.Count) + written.Value) }, Ok);
                    break;
                case TupleTerm { Items: [Atom { Name: K.Error }, var error, var written] }:
                    state = state with { Count = Number(Value(state.Count) + Value(written)) };
                    if (replies is Nil && error is TupleTerm
                        {
                            Items: [Atom { Name: K.Error },
                        TupleTerm { Items: [Atom { Name: S.Full }, _] }]
                        })
                    {
                        state = await Status(state, Ok);
                        break;
                    }
                    await Replies(replies, error);

                    return await Status(state, error);
                default:
                    throw Choice(result);
            }
        }
        if (syncs is Nil) return state;
        var status = await Flush(Current, true);
        await Replies(syncs, status);

        return await Status(state, status);
    }

    // The source look-ahead accepts 'binary'. The public blog functions send
    // 'external', which goes through the next handle call instead.
    private static bool MayGroup(DiskLogEntry log, Term format)
        => format is Atom { Name: K.Binary } || !log.External && format is Atom { Name: S.Internal };
}
