// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using static Erlang.CompressedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;
using Z = Erlang.ZlibNames;

namespace Erlang;

internal sealed partial class RawFileIoCompressed
{
    private async ValueTask<(Term? State, Term Response)> Execute(string state, Term command, Term data)
    {
        if (command is Cons { Head: Atom operation } item)
        {
            if (item.Tail is Cons { Head: var arg, Tail: Nil })
            {
                switch (operation.Name)
                {
                    case F.Seek:
                        return await Position(data, arg);
                    case F.Write:
                        if (state == Opened) return await Write(data, arg);

                        return (null, Failure(F.BadDescriptor));
                    case F.Read:
                        if (state == Active) return await Read(data, arg);

                        return (null, Failure(F.BadDescriptor));
                }
            }
            if (operation.Name == F.ReadLine && item.Tail is Nil)
            {
                if (state == Active) return await Read(data, null);

                return (null, Failure(F.BadDescriptor));
            }
        }

        return (null, Failure(FileProtocol.Enotsup));
    }

    private async ValueTask<(Term? State, Term Response)> Write(Term data, Term vector)
    {
        var handle = Get(data, F.Handle);
        var codec = Get(data, Z.Deflate);
        var size = (Integer)await Call(FileProtocol.Erlang, FileProtocol.IolistSize, vector);
        var result = await Device(handle, F.Write, [await Apply(codec, vector)]);
        if (result is not Atom { Name: F.Ok }) return (null, result);

        return (Advance(data, size.Value), result);
    }

    private async ValueTask<Term> Finish(Term data)
        => await Device(Get(data, F.Handle), F.Write, [await Apply(Get(data, Flush))]);

    private static MapTerm Advance(Term data, BigInteger count)
        => Updated(data, F.Seek, new Integer(Current(data) + count));

    private static BigInteger Current(Term data)
        => Get(data, F.Seek) is Integer number ? number.Value : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private async ValueTask<(Term? State, Term Response)> Position(Term data, Term mark)
    {
        if (mark is Atom) mark = Term.Tuple(mark, Term.I(0));
        if (mark is Integer) mark = Term.Tuple(Term.A(FileProtocol.Bof), mark);
        if (mark is not TupleTerm { Items: [Atom { Name: FileProtocol.Bof or FileProtocol.Cur or F.Eof } kind, Integer offset] })
            return (null, Failure(F.Bad));
        if (kind.Name == F.Eof) return (null, Failure(F.Invalid));
        var desired = offset.Value + (kind.Name == FileProtocol.Cur ? Current(data) : BigInteger.Zero);
        if (desired.Sign < 0) return (null, Failure(F.Invalid));
        if (desired < Current(data))
        {
            if (module == F.Deflate) return (null, Failure(F.Invalid));
            var result = await Device(Get(data, F.Handle), F.Seek, [Term.A(FileProtocol.Bof)]);
            if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, Integer value] } || !value.Value.IsZero)
                return (null, result);
            RequireOk(await Apply(Get(data, ResetCodec)));
            _ = await Prim(F.Wipe, Get(data, BufferKey));
            data = Updated(data, F.Seek, Term.I(0));
        }

        while (Current(data) < desired)
        {
            await context.ReduceAsync();
            var left = desired - Current(data);
            var (next, response) = module == F.Deflate
                ? await Write(data, new BitString(new byte[(int)BigInteger.Min(Fill, left)]))
                : await Read(data, new Integer(BigInteger.Min(Chunk, left)));
            if (module == F.Inflate && response is Atom { Name: F.Eof }) break;
            if (next == null) return (null, response);
            data = next;
        }

        return (data, Success(Get(data, F.Seek)));
    }
}
