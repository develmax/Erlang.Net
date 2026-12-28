// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private async ValueTask<Term> Inflate(BitString input, BigInteger? limit)
    {
        var stream = await Call(Z.Module, Z.Open);
        try
        {
            _ = await Call(
                Z.Module,
                Z.InflateInit,
                stream,
                Term.I(GzipWindow),
                Term.A(Z.Cut)
            );
            if (limit is null)
            {
                var data = await Call(
                    Z.Module,
                    Z.Inflate,
                    stream,
                    input
                );
                _ = await Call(Z.Module, Z.InflateEnd, stream);

                return await Bif(N.Iolist, data);
            }

            // The limit here counts the complete expanded tar stream,
            // including headers and padding, before parsing any member.
            var output = new List<Term>();
            BigInteger total = 0;
            Term next = input;
            while (true)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                var result = await Call(
                    Z.Module,
                    Z.SafeInflate,
                    stream,
                    next
                );
                if (result is not TupleTerm { Items: [Atom { Name: Z.Finished or Z.Continue } step, var chunks] })
                    throw Choice(result);
                total += Number(await Bif(N.IolistSize, chunks));
                if (total > limit.Value) return Failure(Term.A(N.TooBig));
                output.Add(chunks);
                if (step.Name == Z.Finished) return await Bif(N.Iolist, Cons.From(output));
                next = new BitString([]);
            }
        }
        catch (ErlangException failure) when (failure.Reason is not Atom { Name: ErlangErrorReasons.UndefinedFunction })
        {
            // OTP retries the original bytes as an uncompressed archive.
            return input;
        }
        finally
        {
            _ = await Call(Z.Module, Z.Close, stream);
        }
    }
}
