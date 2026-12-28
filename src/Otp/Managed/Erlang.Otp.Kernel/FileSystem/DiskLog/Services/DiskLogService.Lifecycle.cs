// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private async ValueTask<DiskLogState> StartOrAttach(DiskLogState state, Term from, Term options)
    {
        var arg = DiskLogOptions.Read(options);
        if (!Get(S.Log).Equals(Undefined))
        {
            var opened = Current;
            var head = await MakeHead(arg.Head, arg.Format);
            var compare = Compare(
                arg,
                DiskLogOptions.Read(state.Args),
                head,
                opened.Head
            );

            return await Reply(state, from, IsOk(compare) ? await Attach(arg, opened) : compare);
        }
        var result = await OpenFiles(arg);
        if (result is not TupleTerm { Items: [Atom { Name: K.Ok }, var status, var record, var count] })
        {
            _ = await Stop(state);
            _ = await Reply(state, from, result);

            throw Exit(A(ProcessExitReasons.Normal));
        }
        _ = Require(await Attach(arg, DiskLogEntry.Read(record)));
        state = state with { Args = options, Count = count };
        if (!arg.Size.Equals(arg.OldSize))
        {
            var changed = await Catch(ChangeSize(Current, arg.Size));
            if (!IsOk(changed) && changed is not TupleTerm { Items: [Atom { Name: S.Big }, _] }) status = changed;
        }

        return await Reply(state, from, status);
    }

    private async ValueTask<DiskLogState> Reopen(
        DiskLogState state,
        DiskLogEntry log,
        Term from,
        IReadOnlyList<Term> fields
    )
    {
        var status = await Catch(CloseFiles(log));
        if (status is not Atom { Name: S.Closed }) return await Failed(
            state,
            from,
            status,
            fields[3],
            fields[4]
        );
        var moved = await Catch(Rename(log, fields[1]));
        if (!IsOk(moved)) return await Failed(
            state,
            from,
            moved,
            A(S.Reopen),
            I(2)
        );
        var arg = DiskLogOptions.Read(state.Args) with
        {
            Name = log.Name,
            Repair = A(D.Truncate),
            Head = fields[2].Equals(None) ? log.Head : fields[2],
            File = log.File
        };
        var result = await OpenFiles(arg);
        if (result is not TupleTerm { Items: [Atom { Name: K.Ok }, var reply, var record, var count] })
            return await Failed(
                state,
                from,
                result,
                fields[3],
                fields[4]
            );
        Save(DiskLogEntry.Read(record) with { Owners = log.Owners, Head = log.Head, Users = log.Users });
        await Notify(T(A(S.Truncated), state.Count));
        ClearFull();
        if (IsError(reply)) return await Failed(
            state,
            from,
            reply,
            fields[3],
            fields[4]
        );

        return await Reply(state with { Count = count }, from, Ok);
    }

    private ValueTask<DiskLogState> Failed(
        DiskLogState state,
        Term from,
        Term error,
        Term function,
        Term arity
    )
        => Finish(
            state,
            from,
            error,
            T(T(A(S.Failed), error), Term.List(T(A(N.Log), function, arity)))
        );

    private async ValueTask<DiskLogState> Finish(
        DiskLogState state,
        Term from,
        Term result,
        Term reason
    )
    {
        var closed = await Stop(state);
        if (!IsOk(state.Cache))
            result = state.Cache;
        else if (closed is not Atom { Name: S.Closed } && IsOk(result))
            result = closed;
        _ = await Call(N.Server, F.Close, context.Self);
        await Replies(from, result);

        throw Exit(reason);
    }

    private async ValueTask<Term> Stop(DiskLogState state)
    {
        foreach (var queue in new[] { state.Queue, state.Messages })
            foreach (var message in Cons.Items(queue))
                if (message is TupleTerm { Items: [Pid from, _] }) _ = await Reply(state, from, Error(A(N.Stopped)));

        if (Get(S.Log).Equals(Undefined)) return A(S.Closed);
        var log = Current;
        await UnlinkBlocker(log);
        foreach (var owner in Cons.Items(log.Owners))
        {
            var (pid, _) = Pair(owner);
            _ = await Runtime(S.Unlink, pid);
        }
        var result = await Catch(CloseFiles(log));
        context.Dictionary.Remove(A(S.Log));

        return result;
    }

    private async ValueTask<DiskLogState> Reply(DiskLogState state, Term recipient, Term reply)
    {
        _ = await Runtime(K.Send, recipient, T(A(N.Log), context.Self, reply));

        return state;
    }

    private async ValueTask Replies(Term recipients, Term result)
    {
        var reply = T(A(N.Log), context.Self, result);
        while (recipients is Cons list)
        {
            _ = await Runtime(K.Send, list.Head, reply);
            recipients = list.Tail;
        }
        if (recipients is Pid) _ = await Runtime(K.Send, recipients, reply);
        else if (recipients is not Nil) throw Clause();
    }

    private async ValueTask<DiskLogState> CacheError(DiskLogState state, Term from)
    {
        await Replies(from, state.Cache);

        return await Status(state with { Cache = Ok }, state.Cache);
    }

    private async ValueTask<DiskLogState> Status(DiskLogState state, Term status)
    {
        if (status.Equals(state.Error)) return state;
        await Notify(T(A(S.ErrorStatus), status));

        return state with { Error = status };
    }
}
