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
    private async ValueTask<Term> Open(Term name, Term modes)
    {
        if (name is not (Nil or Cons or BitString { IsBinary: true }
            or TupleTerm { Items: [Atom { Name: N.Binary }, BitString { IsBinary: true }] }
            or TupleTerm { Items: [Atom { Name: N.File }, _] }))
            throw Clause(
                N.Open,
                727,
                name,
                modes
            );
        if (modes is not (Nil or Cons)) throw Clause(
            N.DoOpen,
            734,
            name,
            modes
        );
        string mode = N.False;
        bool raw = true;
        var options = new List<Term>();
        while (modes is Cons part)
        {
            switch (part.Head)
            {
                case Atom { Name: N.Read or N.Write } atom when mode == N.False:
                    mode = atom.Name;
                    break;
                case Atom { Name: N.Cooked }:
                    raw = false;
                    break;
                case Atom { Name: N.Compressed }:
                    options.Add(Term.A(N.Compressed));
                    options.Add(Term.A(N.ReadAhead));
                    break;
                default:
                    return Failure(Term.Tuple(name, Term.A(N.Invalid)));
            }
            modes = part.Tail;
        }
        if (modes is Atom { Name: N.Read or N.Write } tail)
        {
            mode = tail.Name;
            options.Clear();
        }
        else if (modes is not Nil)
            return Failure(Term.Tuple(name, Term.A(N.Invalid)));

        return await OpenOne(
            name,
            mode,
            raw,
            options
        );
    }

    private async ValueTask<Term> OpenOne(
        Term name,
        string access,
        bool raw,
        List<Term> options
    )
    {
        bool compress = options.Count > 0;
        var mode = Term.A(access);
        var callback = Functions.Bind(N.FileOperation);
        Term result;
        switch (name)
        {
            case TupleTerm { Items: [Atom { Name: N.Binary }, BitString bytes] } when access == N.Read:
                var input = compress ? await Inflate(bytes, null) : bytes;
                result = await File(N.Open, input, Term.List(Term.A(N.Ram), Term.A(N.Binary), mode));
                break;
            case TupleTerm { Items: [Atom { Name: N.File }, var fd] } when access == N.Read:
                if (!raw || compress)
                    return Failure(Term.Tuple(name, Term.Tuple(Term.A(N.Incompatible), Term.A(raw ? N.Compressed : N.Cooked))));
                var reader = new Reader(
                    fd,
                    mode,
                    Term.I(0),
                    callback
                );
                result = await Position(reader, CurrentPosition);
                if (result is TupleTerm { Items: [Atom { Name: F.Ok }, var pos] })
                {
                    reader.Position = pos;

                    return Success(reader.Record());
                }
                break;
            case Cons or Nil or BitString:
                if (compress && access == N.Read) options[0] = Term.A(N.CompressedOne);
                options.Insert(0, mode);
                options.Insert(0, Term.A(N.Binary));
                if (raw) options.Insert(0, Term.A(N.Raw));
                result = await File(N.Open, name, Cons.From(options));
                break;
            default:
                throw Clause(
                    N.OpenOne,
                    742,
                    name,
                    mode,
                    raw ? Term.List(Term.A(N.Raw)) : Nil.Value,
                    Cons.From(options)
                );
        }

        return result switch
        {
            TupleTerm { Items: [Atom { Name: F.Ok }, var file] } =>
                Success(new Reader(
                    file,
                    mode,
                    Term.I(0),
                    callback
                ).Record()),
            TupleTerm { Items: [Atom { Name: F.Error }, var reason] } => Failure(Term.Tuple(name, reason)),
            _ => throw Choice(result)
        };
    }
}
