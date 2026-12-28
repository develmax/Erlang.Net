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
    private async ValueTask<Term> Client(string function, IReadOnlyList<Term> args)
    {
        Term log = args[0];
        Term request;
        switch (function)
        {
            case F.Close:
            case S.NextFile:
            case S.Increment:
            case D.Sync:
            case S.Unblock:
                request = A(function);
                break;
            case S.Block:
                request = T(A(function), args.Count == 1 ? A(K.True) : args[1]);
                break;
            case S.ChangeNotify:
                request = T(A(function), args[1], args[2]);
                break;
            case S.ChangeSize:
            case S.ChangeHeader:
                request = T(A(function), args[1]);
                break;
            case S.BinaryTruncate:
            case D.Truncate:
                request = T(
                    A(D.Truncate),
                    args.Count == 1 ? None :
                    Success(await Encode(args[1], function == D.Truncate)),
                    A(function),
                    I(args.Count)
                );
                break;
            case S.BinaryReopen:
            case S.Reopen:
                request = T(
                    A(S.Reopen),
                    args[1],
                    args.Count == 2 ? None :
                    Success(await Encode(args[2], function == S.Reopen)),
                    A(function),
                    I(args.Count)
                );
                break;
            default:
                bool internalFormat = function is S.Log or S.LogTerms or S.Async or S.AsyncTerms;
                var format = A(internalFormat ? S.Internal : S.External);
                Term items = function is S.Log or S.BinaryLog or S.Async or S.AsyncBinary
                    ? Term.List(await Encode(args[1], internalFormat))
                    : await Binaries(args[1], internalFormat);
                if (function is S.Async or S.AsyncTerms or S.AsyncBinary or S.AsyncBinaryTerms)
                {
                    Term pid = await Call(N.Server, N.GetPid, log);
                    if (pid.Equals(Undefined)) return Error(A(N.NoLog));
                    _ = await Runtime(K.Send, pid, T(A(S.Async), format, items));

                    return Ok;
                }
                request = T(A(S.Log), format, items);
                break;
        }

        return await new DiskLogRead(context).Request(log, request);
    }

    private ValueTask<Term> Encode(Term value, bool internalFormat)
        => Runtime(internalFormat ? D.Serialize : K.IolistToBinary, value);

    private async ValueTask<Term> Binaries(Term values, bool internalFormat)
    {
        if (!internalFormat)
        {
            Term check = values;
            while (check is Cons { Head: BitString { IsBinary: true }, Tail: var rest }) check = rest;
            if (check is Nil) return values;
        }
        var result = new List<Term>();
        while (values is Cons cell)
        {
            result.Add(await Encode(cell.Head, internalFormat));
            values = cell.Tail;
        }
        if (values is not Nil)
            throw FileSource.Error(
                context,
                internalFormat ? S.TermsToBins : S.BinaryList,
                [values],
                A(ErlangErrorReasons.FunctionClause),
                internalFormat ? S.TermsToBinsLine : S.BinaryListLine,
                module: N.Log,
                source: N.LogSource
            );

        return Cons.From(result);
    }
}
