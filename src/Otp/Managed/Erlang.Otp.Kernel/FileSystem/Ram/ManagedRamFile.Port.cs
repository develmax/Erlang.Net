// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/ram_file.erl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using static Erlang.RamFileNames;
using F = Erlang.LocalFileNames;
using P = Erlang.RamFileDriverProtocol;
using K = Erlang.FileProtocol;

namespace Erlang;

internal sealed partial class ManagedRamFile
{
    private async ValueTask<Term> Open(Term data, Term modes)
    {
        int mode = 0;
        Term options = Nil.Value;
        while (modes is Cons cell)
        {
            switch (cell.Head)
            {
                case Atom { Name: K.Ram }:
                    break;
                case Atom { Name: F.Read }:
                    mode |= P.ReadMode;
                    break;
                case Atom { Name: F.Write }:
                    mode |= P.WriteMode;
                    break;
                case Atom { Name: F.Binary }:
                    options = new Cons(cell.Head, options);
                    break;
                default:
                    return Error(F.Bad);
            }
            modes = cell.Tail;
        }
        if (modes is not Nil) return Error(F.Bad);
        if (mode == 0) mode = P.ReadMode;
        PortTerm port;
        try
        {
            port = (PortTerm)await RuntimeCall(
                PortNames.Open,
                Term.Tuple(Term.A(PortNames.Spawn), Term.String(P.Name)),
                options
            );
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            return Error(error.Reason);
        }
        Term result = await Command(port, new Cons(Header(P.Open, mode), data));
        if (result is TupleTerm { Items: [Atom { Name: F.Error }, _] })
        {
            _ = await Close(port);

            return result;
        }

        return Success(Term.Tuple(Term.A(F.Descriptor), Term.A(F.Ram), port));
    }

    private async ValueTask<Term> Close(Term port)
    {
        try
        {
            _ = await RuntimeCall(PortNames.Close, port);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            // Closing a stale handle succeeds. A trapping owner still removes
            // one matching EXIT message and leaves other messages in place.
        }
        _ = await context.ReceiveErlangAsync(
            value => value is TupleTerm { Items: [Atom { Name: Exit }, var sender, _] } exit
                && sender.Equals(port) ? exit : null,
            Term.I(0)
        );

        return Ok;
    }

    private async ValueTask<Term> Command(Term port, Term request)
    {
        if (request is not BitString { IsBinary: true })
        {
            try
            {
                request = await RuntimeCall(K.IolistToBinary, request);
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
            {
                return Error(error.Reason);
            }
        }
        // A forged non-port descriptor recurses indefinitely in OTP's
        // conversion clause. Keep this condition explicit at the transport.
        if (port is not PortTerm) throw new NotSupportedException(MalformedHandle);
        try
        {
            _ = await RuntimeCall(PortNames.Command, port, request);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            return error.Reason is Atom { Name: F.Bad } ? Error(F.Invalid) : Error(error.Reason);
        }
        var reply = await context.ReceiveErlangAsync(
            value => value switch
        {
            TupleTerm { Items: [var source, TupleTerm { Items: [Atom { Name: PortNames.Data }, Cons response] }] }
                when source.Equals(port) => (Term)response,
            TupleTerm { Items: [Atom { Name: Exit }, var source, _] }
                when source.Equals(port) => Term.A(Died),
            _ => null
        },
            Term.A(K.Infinity)
        );

        return reply is Cons packet ? await Translate(packet.Head, packet.Tail) : Error(Died);
    }

    private async ValueTask<Term> Translate(Term code, Term body)
    {
        if (code.Equals(Term.I(P.OkResponse))) return body is Nil ? Ok : Success(body);
        if (code.Equals(Term.I(P.ErrorResponse)) && body is Cons or Nil)
            return Error(await RuntimeCall(ListToAtom, body));
        bool number = code.Equals(Term.I(P.NumberResponse));
        bool data = code.Equals(Term.I(P.DataResponse));
        if ((number || data) && body is Cons
            {
                Head: var a, Tail: Cons
                {
                    Head: var b, Tail: Cons
                    {
                        Head: var c, Tail: Cons { Head: var d, Tail: var tail }
                    }
                }
            } && (data || tail is Nil))
        {
            if (a is not Integer i || b is not Integer j || c is not Integer k || d is not Integer l)
                throw new ErlangException(ErlangErrorReasons.BadArithmetic);
            var length = new Integer(
                i.Value << (3 * ByteBits) | j.Value << (2 * ByteBits) | k.Value << ByteBits | l.Value
            );

            return number ? Success(length) : Success(Term.Tuple(length, tail));
        }

        return Error(Term.Tuple(Term.A(Malformed), code, body));
    }
}
