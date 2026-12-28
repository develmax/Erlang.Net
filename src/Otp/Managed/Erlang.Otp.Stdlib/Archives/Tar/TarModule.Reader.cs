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
    private sealed class Reader(
        Term handle,
        Term access,
        Term position,
        Term callback
    )
    {
        internal Term Handle => handle;

        internal Term Access => access;

        internal Term Position { get; set; } = position;

        internal Term Callback => callback;

        internal Term Record() => Term.Tuple(
            Term.A(N.Reader),
            Handle,
            Access,
            Position,
            Callback
        );

        internal static Reader? From(Term value)
            => value is TupleTerm { Items: [Atom { Name: N.Reader }, var fd, var mode, var pos, var fun] }
                ? new Reader(
                    fd,
                    mode,
                    pos,
                    fun
                )
                : null;
    }

    internal ValueTask<Term> FileOperation(Term operation, Term payload)
    {
        if (operation is Atom { Name: N.Close }) return File(N.Close, payload);
        if (payload is TupleTerm { Items: [var descriptor, var argument] })
        {
            switch (operation)
            {
                case Atom { Name: N.Write }:
                    return File(N.Write, descriptor, argument);
                case Atom { Name: N.Position }:
                    return File(N.Position, descriptor, argument);
                case Atom { Name: N.Read2 }:
                    return File(N.Read, descriptor, argument);
            }
        }

        throw Clause(
            N.FileOperation,
            816,
            operation,
            payload
        );
    }

    private ValueTask<Term> File(string function, params Term[] args) => Call(N.File, function, args);

    private static Term CurrentPosition => Term.Tuple(Term.A(N.Current), Term.I(0));

    private static Term Result(Term result)
        => result is TupleTerm { Items: [Atom { Name: F.Ok }, var value] } ? value : throw Match(result);

    private static bool IsError(Term value) => value is TupleTerm { Items: [Atom { Name: F.Error }, _] };

    private static void RequireOk(Term result)
    {
        if (result is not Atom { Name: F.Ok }) throw Match(result);
    }

    private async ValueTask<Term> Init(Term handle, Term access, Term callback)
    {
        if (callback is not FunctionTerm { Arity: 2 }) return Failure(Term.A(N.BadArg));
        var reader = new Reader(
            handle,
            access,
            Term.I(0),
            callback
        );
        using var frame = Frame(N.Init, 3, 234);
        reader.Position = Result(await Position(reader, CurrentPosition));

        return Success(reader.Record());
    }

    // OTP captures both the reported seek result and the absolute position
    // obtained by a second callback. An init/3 device can distinguish them.
    private async ValueTask<Term> Position(Reader reader, Term request)
    {
        if (reader.Callback is not FunctionTerm { Arity: 2 } callback)
            throw Clause(
                N.DoPosition,
                2322,
                reader.Record(),
                request
            );
        using var frame = Frame(N.DoPosition, 2, 2324);
        var op = Term.A(N.Position);
        var result = await Apply(callback, op, Term.Tuple(reader.Handle, request));
        if (result is TupleTerm { Items: [Atom { Name: F.Ok }, _] })
            reader.Position = Result(await Apply(callback, op, Term.Tuple(reader.Handle, CurrentPosition)));

        return result;
    }

    private async ValueTask<Term> Read(Reader reader, Term count)
    {
        if (reader.Callback is not FunctionTerm { Arity: 2 } callback)
            throw Clause(
                N.DoRead,
                2334,
                reader.Record(),
                count
            );
        using var frame = Frame(N.DoRead, 2, 2353);
        var result = await Apply(callback, Term.A(N.Read2), Term.Tuple(reader.Handle, count));
        if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, var content] }) return result;
        if (content is Nil or Cons) content = await Bif(N.ListToBinary, content);
        if (content is not BitString { IsBinary: true } bytes) return result;
        reader.Position = new Integer(Number(reader.Position) + bytes.ByteLength);

        return Success(bytes);
    }

    private async ValueTask<Term> Write(Reader reader, Term data)
    {
        if (reader.Callback is not FunctionTerm { Arity: 2 } callback)
            throw Clause(
                N.DoWrite,
                2284,
                reader.Record(),
                data
            );
        using var frame = Frame(N.DoWrite, 2, 2286);
        var result = await Apply(callback, Term.A(N.Write), Term.Tuple(reader.Handle, data));
        if (IsError(result)) return result;
        if (result is not Atom { Name: F.Ok }) throw Choice(result);
        reader.Position = Result(await Position(reader, CurrentPosition));

        return Ok;
    }

    private ValueTask<Term> CloseDevice(Reader reader)
        => reader.Callback is FunctionTerm { Arity: 2 } callback
            ? Apply(callback, Term.A(N.Close), reader.Handle)
            : throw Clause(N.DoClose, 2435, reader.Record());

    private async ValueTask<Term> Close(Term value)
    {
        var reader = Reader.From(value);
        if (reader is not { Access: Atom { Name: N.Read or N.Write } mode })
            return Failure(Term.A(N.Invalid));
        if (mode.Name == N.Write)
        {
            using var pad = Frame(N.Close, 1, 831);
            var zero = new BitString(new byte[BlockSize]);
            var padding = new BitString(new byte[Padding(Number(reader.Position) + BlockSize)]);
            RequireOk(await Write(reader, Term.List(padding, zero, zero)));
        }

        using var frame = Frame(N.Close, 1, mode.Name == N.Write ? 832 : 829);
        RequireOk(await CloseDevice(reader));

        return Ok;
    }
}
