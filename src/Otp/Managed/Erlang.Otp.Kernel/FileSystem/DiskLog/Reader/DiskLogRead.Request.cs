// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server,wrap_log_reader}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using H = Erlang.DiskLogLayout;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogRead
{
    internal async ValueTask<Term> Lookup(Term log)
    {
        Term entries;
        try
        {
            entries = await Call(
                RuntimeEtsFacetNames.Module,
                RuntimeEtsFacetNames.Lookup,
                A(N.Table),
                log
            );
        }
        catch (ErlangException)
        {
            return A(D.Undefined);
        }

        return entries switch
        {
            Nil => A(D.Undefined),
            Cons { Head: TupleTerm { Items: [var key, var pid] }, Tail: Nil } when key.Equals(log) => pid,
            _ => throw new ErlangException(T(A(ErlangErrorReasons.TryClause), entries))
        };
    }

    internal async ValueTask<Term> Request(Term log, Term request)
    {
        Term owner = await Call(N.Server, N.GetPid, log);

        return owner is Atom { Name: D.Undefined } ? Error(A(N.NoLog)) : await SendRequest(owner, request);
    }

    private ValueTask<Term> Read(
        Term log,
        Term continuation,
        Term count,
        bool step
    )
    {
        Term Message(Term position, Term pending) => step
            ? T(A(N.ChunkStep), position, count)
            : T(
                A(D.Chunk),
                position,
                pending,
                count
            );

        return continuation switch
        {
            Atom { Name: F.Start } => Request(log, Message(I(0), Nil.Value)),
            TupleTerm { Items: [Atom { Name: D.Continuation }, var owner, var position, var pending] }
                => SendRequest(owner, Message(position, pending)),
            _ => ValueTask.FromResult(Failure(ErlangErrorReasons.BadArgument, A(D.Continuation)))
        };
    }

    internal async ValueTask<Term> SendRequest(Term owner, Term request)
    {
        var watch = await Runtime(K.Monitor, A(K.Process), owner);
        _ = await Runtime(K.Send, owner, T(context.Self, request));
        TupleTerm? response = await context.ReceiveErlangAsync(
            value =>
        {
            if (value is not TupleTerm tuple) return null;
            if (tuple.Items is [Atom { Name: K.Down }, var reference, Atom { Name: K.Process }, var dead, _]
                && reference.Equals(watch) && dead.Equals(owner))
                return tuple;
            if (tuple.Items is [Atom { Name: N.Log }, var sender, var reply] && sender.Equals(owner)
                && (reply is not TupleTerm data || data.Items.Count >= 2 && data.Items[1] is not Atom { Name: N.Stopped }))
                return tuple;

            return null;
        },
            A(K.Infinity)
        );
        if (response!.Items[0] is Atom { Name: K.Down }) return Error(A(N.NoLog));
        _ = await Runtime(K.Demonitor, watch, Term.List(A(K.Flush)));

        return response.Items[2];
    }
}
