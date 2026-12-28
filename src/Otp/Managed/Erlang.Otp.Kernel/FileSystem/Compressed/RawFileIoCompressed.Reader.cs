// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.CompressedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;
using Z = Erlang.ZlibNames;

namespace Erlang;

internal sealed partial class RawFileIoCompressed
{
    private async ValueTask<(Term? State, Term Response)> Read(Term data, Term? requested)
    {
        var buffer = Get(data, BufferKey);
        try
        {
            while (true)
            {
                if (requested == null)
                {
                    var found = await Prim(B.Find, buffer, Term.I(Newline));
                    if (found is TupleTerm { Items: [Atom { Name: F.Ok }, Integer index] })
                        return await Line(data, buffer, index);
                }
                else
                {
                    var size = await Prim(B.Size, buffer);
                    if (TermOrder.Compare(size, requested) >= 0)
                    {
                        var bytes = await Prim(F.Read, buffer, requested);
                        if (requested is not Integer count) throw new ErlangException(ErlangErrorReasons.BadArithmetic);

                        return (Advance(data, count.Value), Success(bytes));
                    }
                }

                var response = await Device(Get(data, F.Handle), F.Read, [Term.I(Chunk)]);
                if (response is TupleTerm { Items: [Atom { Name: F.Ok }, var input] })
                {
                    var expanded = await Apply(Get(data, Z.Inflate), input);
                    _ = await Prim(B.Write, buffer, await Vector(expanded));
                    await context.ReduceAsync();
                    continue;
                }
                if (response is Atom { Name: F.Eof })
                {
                    var left = (Integer)await Prim(B.Size, buffer);
                    if (left.Value.Sign > 0)
                    {
                        var fragment = await Prim(F.Read, buffer, left);

                        // raw_file_io_inflate returns a two-tuple for the
                        // last unterminated line and retains the old position.
                        return (requested == null ? null : Advance(data, left.Value), Success(fragment));
                    }
                }

                return (null, response);
            }
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            return (null, Failure(error.Reason is Atom { Name: F.Bad } ? F.Bad : DeviceIo));
        }
    }

    private async ValueTask<(Term? State, Term Response)> Line(Term data, Term buffer, Integer index)
    {
        var count = new Integer(index.Value + 1);
        var result = (BitString)await Prim(F.Read, buffer, count);
        var bytes = result.ToArray();
        if (bytes is [.., Return, Newline])
        {
            bytes[^2] = Newline;
            result = new BitString(bytes.AsSpan(0, bytes.Length - 1).ToArray());
        }

        return (Advance(data, count.Value), Success(result));
    }
}
