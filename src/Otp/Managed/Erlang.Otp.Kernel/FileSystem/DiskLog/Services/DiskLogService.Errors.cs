// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using X = Erlang.DiskLogErrorText;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private async ValueTask<Term> FormatError(Term value)
    {
        var prefixes = new Stack<Term>();
        while (true)
        {
            if (value is TupleTerm { Items: [Atom { Name: K.Error }, var reason] })
                value = reason;
            else if (value is TupleTerm { Items: [var node, TupleTerm { Items: [Atom { Name: K.Error }, _] } item] })
            {
                prefixes.Push(await Format(X.Node, node));
                value = item;
            }
            else
                break;
        }
        Term text = value switch
        {
            TupleTerm { Items: [Atom { Name: K.Error }, var module, var error] }
                => await Runtime(
                    D.Apply,
                    module,
                    A(S.FormatError),
                    Term.List(error)
                ),
            TupleTerm { Items: [Atom { Name: S.SizeMismatch }, var before, var requested] }
                => await Format(X.Size, requested, before),
            TupleTerm { Items: [Atom { Name: S.TooSmall }, var name, var size] }
                => await Format(X.TooSmall, size, name),
            TupleTerm { Items: [Atom { Name: S.Mismatch }, var option, var previous, var given] }
                => await Format(
                    X.Mismatch,
                    given,
                    option,
                    previous
                ),
            TupleTerm { Items: [Atom { Name: D.FileError }, var file, var reason] }
                => await Format(X.File, file, await File(S.FormatError, reason)),
            Atom { Name: N.NoLog } => await Format(X.Missing),
            Atom { Name: S.NoNode or S.NodeDown } => await Format(X.NoNode),
            Atom { Name: D.End } => await Format(X.End),
            TupleTerm { Items: [Atom key, var argument] } when SingleError(key.Name) is string pattern
                => await Format(pattern, argument),
            _ => await Format(X.Unknown, value)
        };
        while (prefixes.TryPop(out var prefix)) text = await Runtime(S.Add, prefix, text);

        return text;
    }

    private ValueTask<Term> Format(string pattern, params Term[] arguments)
        => Call(
            IoLibraryDependencies.Formatter,
            D.Format,
            Term.String(pattern),
            Cons.From(arguments)
        );

    private static string? SingleError(string name) => name switch
    {
        F.Bad => X.BadArgument,
        S.ReadOnly => X.ReadOnly,
        S.FormatExternal => X.External,
        S.BlockedLog => X.Blocked,
        S.Full => X.Full,
        S.NotBlocked => X.NotBlocked,
        S.NotOwner => X.NotOwner,
        S.NotBlockedBy => X.NotBlocker,
        S.HaltLog => X.Halt,
        S.SameFile => X.SameFile,
        S.NameOpen => X.AlreadyOpen,
        S.OpenReadWrite => X.OpenReadWrite,
        S.OpenReadOnly => X.OpenReadOnly,
        S.NotWrap => X.NotWrap,
        D.Corrupt => X.Corrupt,
        D.NeedRepair => X.Repair,
        D.NotLog => X.NotLog,
        D.InvalidHeader => X.InvalidHeader,
        D.InvalidIndex => X.Index,
        N.NoContinuation => X.Continuation,
        _ => null
    };
}
