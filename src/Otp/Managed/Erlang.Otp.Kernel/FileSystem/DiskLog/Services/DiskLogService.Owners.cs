// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private static Term? Owner(DiskLogEntry log, Term pid)
    {
        foreach (var item in Cons.Items(log.Owners))
            if (item is TupleTerm { Items: [var candidate, var notify] } && pid.Equals(candidate)) return notify;

        return null;
    }

    private static Term Mismatch(string key, Term previous, Term supplied)
        => Error(T(
            A(S.Mismatch),
            A(key),
            previous,
            supplied
        ));

    private static Term Compare(
        DiskLogOptions arg,
        DiskLogOptions before,
        Term head,
        Term originalHead
    )
    {
        foreach (var item in Cons.Items(arg.Options))
        {
            if (item is not TupleTerm { Items: [Atom key, var value] }) throw Clause();
            switch (key.Name)
            {
                case N.File when !value.Equals(before.File):
                    return Failure(S.NameOpen, before.Name);
                case S.Mode when !value.Equals(before.Mode):
                    return Failure(before.Mode is Atom { Name: D.ReadOnly } ? S.OpenReadOnly : S.OpenReadWrite, before.Name);
                case S.Type when !value.Equals(before.Type):
                    return Mismatch(S.Type, before.Type, value);
                case D.Format when !value.Equals(before.Format):
                    return Mismatch(D.Format, before.Format, value);
                case S.Repair when !value.Equals(before.Repair):
                    return Mismatch(S.Repair, before.Repair, value);
                case S.Size when !value.Equals(before.Size) && before.Type is Atom { Name: D.Wrap }:
                    return Error(T(A(S.SizeMismatch), before.Size, value));
            }
        }

        return !head.Equals(None) && !head.Equals(originalHead) ? Mismatch(S.Head, originalHead, head) : Ok;
    }

    private async ValueTask<Term> Attach(DiskLogOptions options, DiskLogEntry log)
    {
        if (options.LinkTo is not Pid pid)
            Save(log with { Users = Number(Value(log.Users) + 1) });
        else if (Owner(log, pid) is Term previous)
        {
            if (!previous.Equals(options.Notify)) return Mismatch(S.Notify, previous, options.Notify);
        }
        else
        {
            _ = await Runtime(S.Link, pid);
            Save(log with { Owners = new Cons(T(pid, options.Notify), log.Owners) });
        }

        return Success(log.Name);
    }

    private async ValueTask<Term> ChangeNotify(DiskLogEntry log, Term pid, Term notify)
    {
        var old = Owner(log, pid);
        if (old is null) return Failure(S.NotOwner, pid);
        if (old.Equals(notify)) return Ok;
        if (!IsBoolean(notify)) return Bad(S.Notify);
        var rest = await Lists(
            S.Remove,
            pid,
            I(S.OwnerPid),
            log.Owners
        );
        Save(log with { Owners = new Cons(T(pid, notify), rest) });

        return Ok;
    }

    private async ValueTask Block(DiskLogEntry log, Term from, Term queue)
    {
        Save(log with { Status = T(A(S.Blocked), queue), BlockedBy = from });
        if (Owner(log, from) is null) _ = await Runtime(S.Link, from);
    }

    private async ValueTask UnlinkBlocker(DiskLogEntry log)
    {
        if (!log.BlockedBy.Equals(None) && Owner(log, log.BlockedBy) is null)
            _ = await Runtime(S.Unlink, log.BlockedBy);
    }

    private async ValueTask<DiskLogState> Unblock(DiskLogState state, DiskLogEntry log, Term pid)
    {
        if (!pid.Equals(log.BlockedBy)) return state;
        await UnlinkBlocker(log);
        Save(log with { BlockedBy = None, Status = Ok });
        if (state.Messages is not Nil) throw Match(state.Messages);

        return state with { Queue = Empty, Messages = await Lists(S.Reverse, state.Queue) };
    }

    private async ValueTask<DiskLogState> Close(DiskLogState state, Term from, bool exited)
    {
        var log = Current;
        bool owner = Owner(log, from) is not null;
        if (owner)
            log = log with
            {
                Owners = await Lists(
                    S.Remove,
                    from,
                    I(S.OwnerPid),
                    log.Owners
                )
            };
        else if (!exited && Value(log.Users) > 0)
            log = log with { Users = Number(Value(log.Users) - 1) };
        else if (exited)
            return await Unblock(state, log, from);
        else
            return await Reply(state, from, Ok);
        Save(log);
        state = await Unblock(state, log, from);
        if (owner) _ = await Runtime(S.Unlink, from);
        if (log.Owners is Nil && log.Users.Equals(I(0)))
        {
            if (!exited) return await Finish(
                state,
                from,
                Ok,
                A(ProcessExitReasons.Normal)
            );
            _ = await Stop(state);

            throw Exit(A(ProcessExitReasons.Normal));
        }

        return exited ? state : await Reply(state, from, Ok);
    }
}
