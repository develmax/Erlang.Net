// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private async ValueTask<Term> OpenFiles(DiskLogOptions arg)
    {
        bool rotate = arg.Type is Atom { Name: D.Rotate };
        if (!rotate) _ = await Store(D.SetQuiet, arg.Quiet);
        Term head = await MakeHead(arg.Head, arg.Format);
        bool external = arg.Format is Atom { Name: S.External };

        Term Open(
            string layout,
            Term extra,
            Term count,
            Term? status = null
        )
            => T(
                Ok,
                status ?? Success(arg.Name),
                DiskLogEntry.Create(
                    arg,
                    head,
                    layout,
                    extra
                ).Encode(),
                count
            );

        Term Repaired(Term rows, Term bad)
            => T(
                A(D.Repaired),
                arg.Name,
                T(A(S.Recovered), rows),
                T(A(S.BadBytes), bad)
            );

        if (rotate)
        {
            Term started = await Store(
                D.OpenRotateLogFile,
                arg.File,
                arg.Size,
                head
            );

            return started is TupleTerm { Items: [Atom { Name: K.Ok }, var handle] }
                ? Open(S.RotateExternal, handle, I(0)) : started;
        }
        if (arg.Type is Atom { Name: S.Halt })
        {
            Term started = await Catch(Store(
                external ? D.ExtOpen : D.IntOpen,
                arg.File,
                arg.Repair,
                arg.Mode,
                head
            ));
            if (started is TupleTerm
                {
                    Items: [Atom { Name: K.Ok },
                TupleTerm { Items: [_, var cache, TupleTerm { Items: [var rows, _] }, var bytes] }]
                })
                return Open(external ? S.HaltExternal : S.HaltInternal, new DiskLogHalt(cache, bytes, arg.OldSize).Encode(), rows);
            if (!external && started is TupleTerm { Items: [Atom { Name: D.Repaired }, var buffer, var recovered, var bad, var size] })
                return Open(
                    S.HaltInternal,
                    new DiskLogHalt(buffer, size, arg.OldSize).Encode(),
                    recovered,
                    Repaired(recovered, bad)
                );

            return started;
        }
        if (arg.Type is not Atom { Name: D.Wrap }) throw Clause();
        var (maxBytes, maxFiles) = Pair(arg.OldSize);
        Term opened = await Catch(Store(
            external ? D.MfExtOpen : D.MfIntOpen,
            arg.File,
            maxBytes,
            maxFiles,
            arg.Repair,
            arg.Mode,
            head,
            arg.Version
        ));

        return opened switch
        {
            TupleTerm { Items: [Atom { Name: K.Ok }, var handle, var count] }
                => Open(external ? S.WrapExternal : S.WrapInternal, handle, count),
            TupleTerm { Items: [Atom { Name: D.Repaired }, var handle, var rows, var bad, var count] } when !external
                => Open(
                    S.WrapInternal,
                    handle,
                    count,
                    Repaired(rows, bad)
                ),
            _ => opened
        };
    }

    private async ValueTask<Term> CloseFiles(DiskLogEntry log)
    {
        _ = log.Layout switch
        {
            Atom { Name: S.HaltInternal } => await Store(
                D.Close,
                DiskLogHalt.Read(log.Extra).Buffer,
                log.File,
                log.Mode
            ),
            Atom { Name: S.HaltExternal } => await Store(D.Fclose, DiskLogHalt.Read(log.Extra).Buffer, log.File),
            Atom { Name: S.WrapInternal } => await Store(D.MfIntClose, log.Extra, log.Mode),
            Atom { Name: S.WrapExternal } => await Store(D.MfExtClose, log.Extra, log.Mode),
            _ when log.Type is Atom { Name: D.Rotate } => await Store(D.RotateExtClose, log.Extra),
            _ => throw Choice(log.Encode())
        };

        return A(S.Closed);
    }

    private async ValueTask<Term> Flush(DiskLogEntry log, bool sync)
    {
        if (log.IsHalt)
        {
            var halt = DiskLogHalt.Read(log.Extra);
            var (status, buffer) = Pair(await Store(sync ? D.Sync : D.WriteCache, halt.Buffer, log.File));
            Save(log with { Extra = (halt with { Buffer = buffer }).Encode() });

            return status;
        }
        if (!log.IsWrap && log.Type is not Atom { Name: D.Rotate }) throw Clause();
        string operation = sync ? D.MfSync : log.IsWrap ? D.MfWriteCache : D.RotateWriteCache;
        var (reply, handle) = Pair(await Store(operation, log.Extra));
        Save(log with { Extra = handle });

        return reply;
    }

    private async ValueTask<Term> Info(DiskLogEntry log, Term count)
    {
        Term size = log.Type switch
        {
            Atom { Name: D.Wrap } => await Store(D.GetWrapSize, log.Extra),
            Atom { Name: D.Rotate } => await Store(D.GetRotateSize, log.Extra),
            Atom { Name: S.Halt } => DiskLogHalt.Read(log.Extra).Size,
            _ => throw Choice(log.Type)
        };
        var items = new List<Term>();

        void Add(string name, Term value) => items.Add(T(A(name), value));

        Add(S.Name, log.Name);
        Add(N.File, log.File);
        Add(S.Type, log.Type);
        Add(D.Format, log.Format);
        Add(S.Size, size);
        Add(S.Items, count);
        Add(S.Owners, log.Owners);
        Add(S.Users, log.Users);
        if (!log.ReadOnly)
            Add(
                S.Head,
                log.Head switch
                {
                    TupleTerm { Items: [Atom { Name: K.Ok }, var head] } => head,
                    Atom { Name: D.None } or TupleTerm { Items.Count: 3 } => log.Head,
                    _ => throw Choice(log.Head)
                }
            );
        Add(S.Mode, log.Mode);
        Add(S.Status, log.Status);
        Add(N.Node, await Runtime(N.Node));
        if (log.ReadOnly) return Cons.From(items);
        if (log.IsWrap)
        {
            var handle = DiskLogWrap.Read(log.Extra);
            var total = handle.PreviousFull + handle.Full;
            Save(log with { Extra = (handle with { Full = 0, PreviousFull = total }).Encode() });
            Add(S.CurrentBytes, Number(handle.Bytes));
            Add(S.CurrentItems, Number(handle.Items));
            Add(S.TotalItems, count);
            Add(S.Written, Number(handle.Items + handle.PreviousItems));
            Add(S.CurrentFile, Number(handle.Current));
            Add(S.Overflows, T(Number(total), Number(handle.Full)));
        }
        else if (log.IsHalt)
        {
            Add(S.Full, Boolean(!Get(S.IsFull).Equals(Undefined)));
            Add(S.Written, count);
        }
        else
        {
            Add(S.CurrentBytes, Number(DiskLogRotation.Read(log.Extra).Bytes));
            Add(S.TotalItems, count);
        }

        return Cons.From(items);
    }
}
