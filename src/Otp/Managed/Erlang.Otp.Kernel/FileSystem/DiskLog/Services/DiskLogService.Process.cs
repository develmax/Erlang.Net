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
    private async ValueTask<Term> Loop(DiskLogState state)
    {
        while (true)
        {
            Term message;
            if (state.Messages is Cons pending)
            {
                message = pending.Head;
                state = state with { Messages = pending.Tail };
            }
            else if (state.Messages is Nil)
                message = (await context.ReceiveErlangAsync(static item => item, A(K.Infinity)))!;
            else
                throw Clause();

            switch (message)
            {
                case TupleTerm { Items: [var from, Atom { Name: D.WriteCache }] } when from.Equals(context.Self):
                    var flushed = await Catch(WriteCache());
                    if (!IsOk(flushed)) state = state with { Cache = flushed };
                    break;
                case TupleTerm { Items: [var from, TupleTerm { Items: [Atom { Name: S.InternalOpen }, var options] }] }:
                    state = await StartOrAttach(state, from, options);
                    break;
                case TupleTerm { Items: [Atom { Name: D.Exit }, var from, var reason] }:
                    if (from.Equals(state.Parent) || from.Equals(state.Server))
                    {
                        _ = await Stop(state);

                        throw Exit(reason);
                    }
                    state = await Close(state, from, true);
                    break;
                case TupleTerm { Items: [Atom { Name: S.System }, var from, var request] }:
                    return await Call(
                        SysLibraryNames.Module,
                        S.HandleSystem,
                        request,
                        from,
                        state.Parent,
                        A(N.Log),
                        Empty,
                        state.Encode()
                    );
                case TupleTerm { Items: [var from, Atom { Name: F.Close }] }:
                    state = await Close(state, from, false);
                    break;
                case TupleTerm { Items: [var from, Atom { Name: N.Info }] }:
                    state = await Reply(state, from, await Info(Current, state.Count));
                    break;
                case TupleTerm { Items: [Atom { Name: S.Async }, _, _] }:
                    state = await Dispatch(
                        state,
                        message,
                        Empty,
                        message
                    );
                    break;
                case TupleTerm { Items: [var from, var request] } when IsRequest(request):
                    state = await Dispatch(
                        state,
                        message,
                        from,
                        request
                    );
                    break;
            }
        }
    }

    private async ValueTask<Term> WriteCache() => await Flush(Current, false);

    private static bool IsRequest(Term value) => value is
        Atom { Name: S.Unblock or D.Sync or S.Increment or S.NextFile }
        or TupleTerm { Items: [Atom { Name: S.Block or S.ChangeHeader or S.ChangeSize }, _] }
        or TupleTerm { Items: [Atom { Name: S.Log or N.ChunkStep or S.ChangeNotify }, _, _] }
        or TupleTerm { Items: [Atom { Name: D.Truncate or D.Chunk }, _, _, _] }
        or TupleTerm { Items: [Atom { Name: S.Reopen }, _, _, _, _] };

    private async ValueTask<DiskLogState> Dispatch(
        DiskLogState state,
        Term message,
        Term from,
        Term request
    )
    {
        var fields = (request as TupleTerm)?.Items;
        string operation = ((Atom)(fields?[0] ?? request)).Name;
        bool read = operation is D.Chunk or N.ChunkStep;
        bool post = operation == S.Async;
        if (Get(S.Log).Equals(Undefined) && operation is S.Log or S.Async or S.Block or D.Sync or D.Truncate
            or D.Chunk or N.ChunkStep or S.ChangeNotify or S.ChangeHeader or S.ChangeSize or S.Increment or S.NextFile)
            return state with { Queue = new Cons(message, state.Queue) };

        var log = Current;

        async ValueTask<DiskLogState> Reject(string reason)
        {
            if (!post) return await Reply(state, from, Failure(reason, log.Name));
            await Notify(T(A(reason == S.ReadOnly ? D.ReadOnly : reason), fields![2]));

            return state;
        }

        if (operation == S.Unblock)
        {
            if (!log.Blocked) return await Reject(S.NotBlocked);
            if (!from.Equals(log.BlockedBy)) return await Reject(S.NotBlockedBy);

            return await Reply(await Unblock(state, log, from), from, Ok);
        }
        if (log.ReadOnly && !read && operation is not (S.Block or S.ChangeNotify)) return await Reject(S.ReadOnly);
        if (operation is S.Increment or S.NextFile && log.IsHalt) return await Reject(S.HaltLog);
        if (operation == S.Increment && !log.IsWrap) return await Reject(S.RotateLog);
        if (log.Blocked && !(read && log.BlockedBy.Equals(from)))
        {
            if (log.Reject || !post && log.BlockedBy.Equals(from) || operation == S.Reopen)
                return await Reject(S.BlockedLog);

            return state with { Queue = new Cons(message, state.Queue) };
        }
        if (!log.Blocked && !IsOk(state.Cache) &&
            operation is D.Truncate or D.Chunk or N.ChunkStep or S.Increment or S.NextFile or S.Reopen)
            return await CacheError(state, Term.List(from));

        switch (operation)
        {
            case S.Log:
            case S.Async:
                if (log.External && fields![1] is Atom { Name: S.Internal }) return await Reject(S.FormatExternal);

                return await Batch(
                    state,
                    log,
                    from,
                    fields![2],
                    false
                );
            case D.Sync:
                return await Batch(
                    state,
                    log,
                    from,
                    Empty,
                    true
                );
            case S.Block:
                await Block(log, from, fields![1]);

                return await Reply(state, from, Ok);
            case D.Chunk:
                return await Reply(state, from, await Chunk(
                    log,
                    fields![1],
                    fields[2],
                    fields[3]
                ));
            case N.ChunkStep:
                return await Reply(
                    state,
                    from,
                    log.Layout is Atom { Name: S.WrapInternal }
                    ? await Store(
                        D.MfIntChunkStep,
                        log.Extra,
                        fields![1],
                        fields[2]
                    ) : Failure(S.NotWrap, log.Name)
                );
            case S.ChangeNotify:
                return await Reply(state, from, await ChangeNotify(log, fields![1], fields[2]));
            case S.ChangeHeader:
                var checkedHead = await CheckHead(fields![1], log.Format);
                if (IsError(checkedHead)) return await Reply(state, from, checkedHead);
                Save(log with { Head = await MakeHead(Require(checkedHead), log.Format) });

                return await Reply(state, from, Ok);
            case S.ChangeSize:
                var size = fields![1];
                if (!(log.IsHalt ? ValidSize(size) : ValidPair(size))) return await Reply(state, from, Bad(S.Size));
                var result = await Catch(ChangeSize(log, size));
                if (result is TupleTerm { Items: [Atom { Name: S.Big }, var current] })
                    return await Reply(state, from, Error(T(A(S.TooSmall), log.Name, current)));
                if (!IsOk(result)) state = await Status(state, result);

                return await Reply(state, from, result);
            case S.NextFile:
            case S.Increment:
                return await Next(state, log, from);
            case D.Truncate:
                var head = fields![1].Equals(None) ? log.Head : fields[1];
                var status = await Catch(Truncate(log, head));
                if (!IsOk(status)) return await Failed(
                    state,
                    from,
                    status,
                    fields[2],
                    fields[3]
                );
                ClearFull();
                await Notify(T(A(S.Truncated), state.Count));
                state = await Status(state, Ok);

                return await Reply(state with { Count = I(head.Equals(None) ? 0 : 1) }, from, Ok);
            case S.Reopen:
                if (log.File.Equals(fields![1])) return await Reject(S.SameFile);

                return await Reopen(
                    state,
                    log,
                    from,
                    fields
                );
            default:
                throw Clause();
        }
    }

    private async ValueTask<DiskLogState> Next(DiskLogState state, DiskLogEntry log, Term from)
    {
        if (!log.IsWrap)
        {
            Save(log with { Extra = await Store(D.DoRotate, log.Extra, log.Head) });

            return await Reply(state, from, Ok);
        }
        var result = await Catch(Advance(log));
        switch (result)
        {
            case TupleTerm { Items: [Atom { Name: K.Ok }, var value, var lost] }:
                Save(DiskLogEntry.Read(value));
                await Notify(T(log.Type, lost));

                return await Reply(state with { Count = Number(Value(state.Count) - Value(lost)) }, from, Ok);
            case TupleTerm { Items: [Atom { Name: K.Error }, var error, var value] }:
                Save(DiskLogEntry.Read(value));

                return await Reply(await Status(state, error), from, error);
            default:
                throw Choice(result);
        }
    }
}
