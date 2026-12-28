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
    private static Term Bad(string key) => Failure(F.Bad, A(key));

    private static bool ValidPair(Term size)
        => size is TupleTerm { Items: [Integer bytes, Integer files] }
            && bytes.Value.Sign > 0 && bytes.Value <= ulong.MaxValue
            && files.Value.Sign > 0 && files.Value < DiskLogLayout.MaximumFiles;

    private static bool ValidSize(Term size)
        => size is Atom { Name: K.Infinity } || size is Integer number && number.Value.Sign > 0;

    private async ValueTask<Term> Check(Term options)
    {
        var arg = DiskLogOptions.Create(context.Self, options);
        while (options is Cons { Head: TupleTerm { Items: [Atom key, var value] } } cell)
        {
            DiskLogOptions? next = key.Name switch
            {
                N.File when value is Atom or Cons or Nil => arg with { File = value },
                S.LinkTo when value is Pid or Atom { Name: D.None } => arg with { LinkTo = value },
                S.Name => arg with { Name = value },
                S.Repair when IsBoolean(value) || value is Atom { Name: D.Truncate } => arg with { Repair = value },
                S.Size when ValidSize(value) => arg with { Size = value },
                S.Size when ValidPair(value) => arg with { Size = value },
                S.Type when value is Atom { Name: S.Halt or D.Wrap or D.Rotate } => arg with { Type = value },
                D.Format when value is Atom { Name: S.Internal or S.External } => arg with { Format = value },
                S.Notify when IsBoolean(value) => arg with { Notify = value },
                S.HeadFunction or S.Head => arg with { Head = cell.Head },
                S.Mode when value is Atom { Name: D.ReadOnly or K.ReadWrite } => arg with { Mode = value },
                D.Quiet when IsBoolean(value) => arg with { Quiet = value },
                _ => null
            };
            if (next == null) return Failure(F.Bad, options);
            arg = next;
            options = cell.Tail;
        }
        if (options is not Nil) return Failure(F.Bad, options);
        var head = arg.Head.Equals(None) ? Success(None) : await CheckHead(arg.Head, arg.Format);
        if (arg.Name.Equals(I(0))) return Bad(S.Name);
        if (arg.File.Equals(None))
        {
            try
            {
                arg = arg with { File = await Lists(D.Concat, Term.List(arg.Name, Term.String(S.NameSuffix))) };
            }
            catch (ErlangException)
            {
                return Bad(N.File);
            }
        }
        if (arg.Repair is Atom { Name: D.Truncate } && arg.Mode is Atom { Name: D.ReadOnly }) return Bad(S.RepairReadOnly);
        if (arg.Type is Atom { Name: S.Halt } && arg.Size is TupleTerm) return Bad(S.Size);
        if (arg.Type is Atom { Name: D.Wrap })
        {
            var (old, version) = Pair(await Store(D.ReadSizeFileVersion, arg.File));
            if (IsError(head)) return head;
            var missing = old.Equals(T(I(0), I(0)));
            if (arg.Size is Atom { Name: K.Infinity })
            {
                if (missing) return Bad(S.Size);
                arg = arg with { Size = old };
            }
            else if (!missing && !old.Equals(arg.Size) && !(arg.Repair is Atom { Name: D.Truncate } && arg.Size is TupleTerm))
            {
                if (arg.Mode is Atom { Name: D.ReadOnly }) return Error(T(A(S.SizeMismatch), old, arg.Size));
                if (arg.Size is not TupleTerm) return Bad(S.Size);
            }
            arg = arg with { OldSize = missing ? arg.Size : old, Version = version };
        }
        if (IsError(head)) return head;
        if (arg.Type is Atom { Name: D.Rotate }) arg = arg with { Format = A(S.External) };

        return Success((arg with { Head = Require(head) }).Encode());
    }

    private async ValueTask<Term> CheckHead(Term head, Term format)
    {
        if (head is TupleTerm { Items: [Atom { Name: S.Head }, var data] })
        {
            if (data.Equals(None)) return Success(None);
            if (format is Atom { Name: S.External })
            {
                try
                {
                    _ = await Encode(data, false);
                }
                catch (ErlangException)
                {
                    return Bad(S.Head);
                }
            }

            return Success(head);
        }
        if (head is TupleTerm { Items: [Atom { Name: S.HeadFunction }, TupleTerm { Items: [Atom, Atom, Cons or Nil] } mfa] })
            return Success(mfa);

        return Bad(S.Head);
    }

    private async ValueTask<Term> MakeHead(Term head, Term format)
        => head is TupleTerm { Items: [Atom { Name: S.Head }, var value] }
            ? Success(await Encode(value, format is Atom { Name: S.Internal })) : head;
}
