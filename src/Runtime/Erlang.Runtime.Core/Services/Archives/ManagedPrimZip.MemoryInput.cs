// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.PrimZipNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip
{
    private async ValueTask<Term> MemoryInput(Term command, Term state)
    {
        if (command is TupleTerm { Items: [Atom { Name: F.Open }, var file, _] })
        {
            Term data = file switch
            {
                TupleTerm { Items: [_, var payload] } => payload,
                BitString { IsBinary: true } => file,
                Cons or Nil => new BitString([]),
                _ => throw Clause(
                    N.Memory,
                    MemoryLine,
                    command,
                    state
                )
            };

            return Term.Tuple(Term.I(0), data);
        }
        if (command is TupleTerm { Items: [Atom { Name: N.FileInfo }, var requested] })
        {
            while (requested is TupleTerm { Items: [_, var payload] }) requested = payload;
            var (kind, size) = requested switch
            {
                BitString { IsBinary: true } binary => (N.Regular, binary.ByteLength),
                Atom { Name: F.Directory } => (F.Directory, 0),
                _ => throw new ErlangException(ErlangErrorReasons.IfClause)
            };

            return Info(
                Term.I(size),
                Term.A(kind),
                await Bif(N.LocalTime),
                0
            );
        }
        if (state is not TupleTerm { Items: [var current, var contents] })
            throw Clause(
                N.Memory,
                MemoryLine,
                command,
                state
            );
        switch (command)
        {
            case TupleTerm { Items: [Atom { Name: F.Read }, var count] }:
                return await ReadMemory(
                    state,
                    contents,
                    current,
                    count,
                    false
                );
            case TupleTerm { Items: [Atom { Name: F.Pread }, var start, var length] }:
                return await ReadMemory(
                    state,
                    contents,
                    start,
                    length,
                    true
                );
            case TupleTerm { Items: [Atom { Name: N.Seek }, Atom { Name: N.Beginning }, var offset] }:
                return Term.Tuple(offset, contents);
            case TupleTerm { Items: [Atom { Name: N.Seek }, Atom { Name: N.Current }, var relative] }:
                return Term.Tuple(await Add(current, relative), contents);
            case TupleTerm { Items: [Atom { Name: N.Seek }, Atom { Name: F.Eof }, var delta] }:
                Term size = contents is BitString bits ? Term.I(bits.ByteLength)
                    : throw new ErlangException(ErlangErrorReasons.BadArgument);

                return Term.Tuple(await Add(size, delta), contents);
            case TupleTerm { Items: [Atom { Name: F.Pwrite }, var position, var bytes] }:
                return Term.Tuple(current, await Replace(contents, position, bytes));
            case TupleTerm { Items: [Atom { Name: F.Write }, var next] }:
                var updated = await Add(current, await Bif(N.IolistSize, next));

                return Term.Tuple(updated, await Replace(contents, current, next));
            case Atom { Name: F.Close }:
                return contents;
            case TupleTerm { Items: [Atom { Name: F.Close }, var filename] }:
                return Term.Tuple(filename, contents);
            default:
                throw Clause(
                    N.Memory,
                    MemoryLine,
                    command,
                    state
                );
        }
    }

    private ValueTask<Term> Add(Term first, Term second)
        => first is Integer a && second is Integer b
            ? ValueTask.FromResult<Term>(new Integer(a.Value + b.Value))
            : Bif(N.Add, first, second);

    private async ValueTask<Term> ReadMemory(
        Term state,
        Term source,
        Term start,
        Term length,
        bool positioned
    )
    {
        Term eof = Term.A(F.Eof);
        if (!positioned && source is BitString input && start.CompareTo(Term.I(input.ByteLength)) >= 0)
            return Term.Tuple(eof, Term.Tuple(await Add(start, length), source));
        if (source is not BitString binary || start is not Integer at || at.Value.Sign < 0 || at.Value > binary.ByteLength)
            return Term.Tuple(eof, state);
        BigInteger count;
        if (length is Integer size && size.Value.Sign >= 0)
            count = size.Value;
        else if (!positioned && length is FloatTerm real && (double)at.Value + real.Value > binary.ByteLength)
            count = binary.ByteLength - at.Value;
        else
            return Term.Tuple(eof, state);
        if (at.Value + count > binary.ByteLength)
        {
            if (positioned || !binary.IsBinary) return Term.Tuple(eof, state);
            count = binary.ByteLength - at.Value;
        }
        if ((at.Value + count) * Unit > binary.BitLength) return Term.Tuple(eof, state);
        var chunk = binary.SliceBits((int)at.Value * Unit, (int)count * Unit);

        return Term.Tuple(chunk, Term.Tuple(new Integer(at.Value + count), source));
    }
}
