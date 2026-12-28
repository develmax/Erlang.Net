// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using E = Erlang.RuntimeEtsFacetNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private async ValueTask<Term> Server(string function, IReadOnlyList<Term> args, Func<ErlangException> clause)
    {
        switch (function)
        {
            case F.StartLink:
                return await Call(
                    K.GenServer,
                    F.StartLink,
                    T(A(S.Local), A(N.Server)),
                    A(N.Server),
                    Empty,
                    Empty
                );
            case F.Start:
                return await EnsureStarted();
            case F.Open:
                if (args[0] is not TupleTerm { Items: [Atom { Name: K.Ok }, var options] }) return args[0];
                _ = await EnsureStarted();

                return await ServerCall(T(A(F.Open), options));
            case F.Close:
                return await ServerCall(T(A(F.Close), args[0]));
            case S.All:
                _ = await EnsureStarted();
                var rows = await Call(
                    E.Module,
                    S.Match,
                    A(N.Table),
                    T(A(S.AllKeys), A(S.Any))
                );
                var names = Cons.From(Cons.Items(rows).Select(row => row is Cons m ? m.Head : throw new ErlangException(F.Bad)));

                return await Lists(S.Sort, names);
            case S.Init:
                if (args[0] is not Nil) throw clause();
                _ = await Runtime(S.Flag, A(S.TrapExit), A(K.True));
                var flags = Term.List(A(S.Named), A(S.Set));
                _ = await Call(
                    E.Module,
                    E.New,
                    A(N.Table),
                    flags
                );
                _ = await Call(
                    E.Module,
                    E.New,
                    A(S.Pids),
                    flags
                );

                return Success(T(A(S.State), Empty));
            case S.HandleCall:
                if (args[0] is TupleTerm { Items: [Atom { Name: F.Open }, _] })
                    return await StartClients(Term.List(T(args[0], args[1])), args[2]);
                if (args[0] is not TupleTerm { Items: [Atom { Name: F.Close }, var pid] }) throw clause();
                await EraseLog(pid, true);

                return T(A(S.Reply), Ok, args[2]);
            case S.HandleInfo:
                if (args[0] is TupleTerm { Items: [Atom { Name: S.PendingReply }, var worker, var result] })
                    return await Completed(worker, result, args[1]);
                if (args[0] is TupleTerm { Items: [Atom { Name: D.Exit }, var lost, _] }) await EraseLog(lost, false);

                return T(A(S.NoReply), args[1]);
            case S.HandleCast:
                return T(A(S.NoReply), args[1]);
            case S.Terminate:
                return Ok;
            case S.CodeChange:
                return Success(args[1]);
            default:
                throw clause();
        }
    }

    private ValueTask<Term> ServerCall(Term request)
        => Call(
            K.GenServer,
            K.Call,
            A(N.Server),
            request,
            A(K.Infinity)
        );

    private async ValueTask<Term> EnsureStarted()
    {
        if ((await Runtime(S.Where, A(N.Server))).Equals(Undefined))
        {
            await EnsureChild(S.Sup, S.Supervisor, S.SupervisorShutdown);
            await EnsureChild(N.Server, S.Worker, S.ServerShutdown);
        }

        return Ok;
    }

    private async ValueTask EnsureChild(string module, string type, int shutdown)
    {
        var child = T(
            A(module),
            T(A(module), A(F.StartLink), Empty),
            A(S.Permanent),
            I(shutdown),
            A(type),
            Term.List(A(module))
        );
        Term result = await Call(
            SupervisorLibraryNames.Module,
            S.StartChild,
            A(S.SafeSupervisor),
            child
        );
        if (result is TupleTerm { Items: [Atom { Name: K.Error }, TupleTerm { Items: [Atom { Name: S.AlreadyStarted }, _] }] })
            return;
        _ = Require(result);
    }

    private async ValueTask EraseLog(Term pid, bool unlink)
    {
        var name = await Runtime(S.Get, pid);
        if (name.Equals(Undefined)) return;
        var registered = await new DiskLogRead(context).Lookup(name);
        if (!registered.Equals(Undefined))
        {
            if (!registered.Equals(pid)) throw Choice(registered);
            foreach (var (table, key) in new[] { (N.Table, name), (S.Pids, pid) })
            {
                var deleted = await Call(
                    E.Module,
                    E.Delete,
                    A(table),
                    key
                );
                if (deleted is not Atom { Name: K.True }) throw Match(deleted);
            }
        }
        _ = await Runtime(S.Erase, pid);
        if (unlink) _ = await Runtime(S.Unlink, pid);
    }

    private static Term Pending(Term state) => state is TupleTerm { Items: [Atom { Name: S.State }, var pending] }
        ? pending : throw new ErlangException(T(A(RawFileStateNames.BadRecord), state));

    private async ValueTask<Term> StartClients(Term clients, Term state)
    {
        while (clients is Cons cell)
        {
            var (request, from) = Pair(cell.Head);
            if (request is not TupleTerm { Items: [Atom { Name: F.Open }, var options] } || !DiskLogOptions.IsRecord(options))
                throw Clause();
            var name = DiskLogOptions.Read(options).Name;
            var pending = Pending(state);
            var search = await Lists(
                S.Search,
                name,
                I(S.PendingName),
                pending
            );
            if (search is TupleTerm { Items: [Atom { Name: N.Pair }, var previous] } && DiskLogPending.IsRecord(previous)
                && DiskLogPending.Read(previous).Name.Equals(name))
            {
                var entry = DiskLogPending.Read(previous);
                var queue = await Runtime(S.Add, entry.Clients, Term.List(cell.Head));
                var updated = (entry with { Clients = queue }).Encode();
                state = T(A(S.State), await Lists(
                    S.Replace,
                    name,
                    I(S.PendingName),
                    pending,
                    updated
                ));
            }
            else if (search is Atom { Name: D.False })
            {
                var pid = await new DiskLogRead(context).Lookup(name);
                bool attach = !pid.Equals(Undefined);
                if (!attach)
                {
                    var start = await Call(
                        SupervisorLibraryNames.Module,
                        S.StartChild,
                        A(S.Sup),
                        Term.List(context.Self)
                    );
                    if (start is not TupleTerm { Items: [Atom { Name: K.Ok }, var child] })
                    {
                        _ = await Call(
                            K.GenServer,
                            S.Reply,
                            from,
                            start
                        );
                        clients = cell.Tail;
                        continue;
                    }
                    pid = child;
                }
                _ = await Runtime(S.Spawn, OpenWorker(pid, options));
                var record = new DiskLogPending(
                    name,
                    pid,
                    request,
                    from,
                    Boolean(attach),
                    Empty
                );
                state = T(A(S.State), new Cons(record.Encode(), pending));
            }
            else
                throw Choice(search);
            clients = cell.Tail;
        }
        if (clients is not Nil) throw Clause();

        return T(A(S.NoReply), state);
    }

    private async ValueTask<Term> Completed(Term pid, Term result, Term state)
    {
        var pending = Pending(state);
        var found = await Lists(
            S.Search,
            pid,
            I(S.PendingPid),
            pending
        );
        if (found is not TupleTerm { Items: [Atom { Name: N.Pair }, var record] } || !DiskLogPending.IsRecord(record))
            throw Match(found);
        var entry = DiskLogPending.Read(record);
        if (!entry.Pid.Equals(pid)) throw Match(found);
        var next = T(A(S.State), await Lists(
            S.Remove,
            pid,
            I(S.PendingPid),
            pending
        ));
        bool attach = entry.Attach is Atom { Name: K.True };
        if (attach && result.Equals(Error(A(N.NoLog))))
            return await StartClients(new Cons(T(entry.Request, entry.From), entry.Clients), next);
        if (!attach && !IsError(result))
        {
            _ = await Runtime(S.Put, pid, entry.Name);
            _ = await Runtime(S.Link, pid);
            _ = await Call(
                E.Module,
                E.Insert,
                A(S.Pids),
                T(pid, entry.Name)
            );
            _ = await Call(
                E.Module,
                E.Insert,
                A(N.Table),
                T(entry.Name, pid)
            );
        }
        _ = await Call(
            K.GenServer,
            S.Reply,
            entry.From,
            result
        );

        return await StartClients(entry.Clients, next);
    }
}
