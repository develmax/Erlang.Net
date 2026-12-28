// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using D = Erlang.DiskLogStorageNames;
using H = Erlang.DiskLogLayout;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogStorage
{
    private ValueTask<Term> Archive(Term name, BigInteger index)
        => Call(ListModuleNames.Module, D.Concat, Term.List(
            name,
            Term.String(D.Dot),
            Number(index),
            Term.String(D.Archive)
        ));

    private async ValueTask<Term> RotateFiles(Term name, BigInteger count)
    {
        if (count.IsZero)
        {
            _ = await File(F.Delete, name);

            return Ok;
        }
        while (count > 1)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            _ = await File(F.Rename, await Archive(name, count - 2), await Archive(name, count - 1));
            count--;
        }
        var first = await Extension(name, I(0));
        if (IsOk(await File(F.Rename, name, first))) await Compress(first);

        return Ok;
    }

    private async ValueTask Compress(Term name)
    {
        var archive = await Call(ListModuleNames.Module, D.Concat, Term.List(name, Term.String(D.Archive)));
        var input = Matched(await File(F.Open, name, Term.List(A(K.Read), A(K.Binary))));
        Term? output = null;
        try
        {
            output = Matched(await File(F.Open, archive, Term.List(A(K.Write))));
            var stream = await Call(ZlibNames.Module, F.Open);
            try
            {
                _ = await Call(
                    ZlibNames.Module,
                    D.DeflateInit,
                    stream,
                    A(D.Default),
                    A(D.Deflated),
                    I(H.GzipWindow),
                    I(H.GzipMemory),
                    A(D.Default)
                );
                while (true)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    var reply = await File(F.Read, input, I(H.CompressBytes));
                    if (reply is Atom { Name: K.Eof })
                    {
                        var last = await Call(
                            ZlibNames.Module,
                            D.Deflate,
                            stream,
                            new BitString([]),
                            A(D.Finish)
                        );
                        _ = await File(F.Write, output, last);
                        break;
                    }
                    if (reply is not TupleTerm { Items: [Atom { Name: K.Ok }, var data] }) throw Choice(reply);
                    var bytes = await Call(
                        ZlibNames.Module,
                        D.Deflate,
                        stream,
                        data
                    );
                    _ = await File(F.Write, output, bytes);
                }
                _ = await Call(ZlibNames.Module, D.DeflateEnd, stream);
            }
            finally
            {
                _ = await Call(ZlibNames.Module, F.Close, stream);
            }
        }
        finally
        {
            _ = await File(F.Close, input);
            if (output != null) _ = await File(F.Close, output);
        }
        _ = await File(F.Delete, name);
    }
}
