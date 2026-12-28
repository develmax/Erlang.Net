// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using N = Erlang.PrimZipNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip
{
    private static bool Zero(Term value) => value is Integer n && n.Value.IsZero;

    private static TupleTerm Pair(Term term)
        => term is TupleTerm { Items.Count: 2 } pair ? pair : throw Match(term);

    private ValueTask<Term> Subtract(Term offset, Term count)
        => offset is Integer a && count is Integer b
            ? ValueTask.FromResult<Term>(new Integer(a.Value - b.Value))
            : Bif(N.Subtract, offset, count);

    private async ValueTask<TupleTerm> Split(Term left, Term right, Term offset)
    {
        var pending = new Stack<(Term Left, Term Tail)>();
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (Zero(offset)) break;
            if (left is BitString { BitLength: 0 })
            {
                if (right is BitString { IsBinary: true })
                {
                    var halves = Pair(await Bif(N.SplitBinary, right, offset));
                    left = halves.Items[0];
                    right = halves.Items[1];
                    break;
                }
                if (right is not (Cons or Nil)) throw Clause(
                    N.SplitList,
                    SplitListLine,
                    right,
                    offset
                );
                left = Nil.Value;
                continue;
            }
            if (right is BitString { IsBinary: true })
            {
                right = Term.List(right);
                continue;
            }
            if (right is not Cons cell)
                throw Clause(
                    N.Splitter,
                    SplitLine,
                    left,
                    right,
                    offset
                );
            if (cell.Head is Integer)
            {
                left = Term.List(left, cell.Head);
                right = cell.Tail;
                offset = await Subtract(offset, Term.I(1));
                continue;
            }
            if (cell.Head is not (Cons or Nil or BitString { IsBinary: true }))
                throw Clause(
                    N.Splitter,
                    SplitLine,
                    left,
                    right,
                    offset
                );
            Term size = await Bif(N.IolistSize, cell.Head);
            if (size.CompareTo(offset) > 0)
            {
                pending.Push((left, cell.Tail));
                left = cell.Head is BitString ? new BitString([]) : Nil.Value;
                right = cell.Head;
            }
            else
            {
                left = new Cons(left, cell.Head);
                right = cell.Tail;
                offset = await Subtract(offset, size);
            }
        }
        // The caller observes the nested list shape and binary tails.
        while (pending.TryPop(out var frame))
        {
            left = new Cons(frame.Left, left);
            right = Term.List(right, frame.Tail);
        }

        return Term.Tuple(left, right);
    }

    private async ValueTask<Term> Skip(Term right, Integer offset)
    {
        var tails = new Stack<Term>();
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (right is BitString { IsBinary: true } bits)
            {
                int start = offset.Value > bits.ByteLength ? bits.ByteLength : (int)offset.Value;
                right = bits.SliceBits(start * Unit, bits.BitLength - start * Unit);
                break;
            }
            if (right is not (Cons or Nil))
                throw Clause(
                    N.SkipList,
                    SkipListLine,
                    right,
                    offset
                );
            if (Zero(offset)) break;
            if (right is not Cons cell)
                throw Clause(
                    N.Skipper,
                    SkipLine,
                    right,
                    offset
                );
            if (cell.Head is Integer)
            {
                offset = new Integer(offset.Value - 1);
                right = cell.Tail;
                continue;
            }
            if (cell.Head is not (Cons or Nil or BitString { IsBinary: true }))
                throw Clause(
                    N.Skipper,
                    SkipLine,
                    right,
                    offset
                );
            var size = (Integer)await Bif(N.IolistSize, cell.Head);
            if (size.Value > offset.Value)
            {
                tails.Push(cell.Tail);
                right = cell.Head;
            }
            else
            {
                offset = new Integer(offset.Value - size.Value);
                right = cell.Tail;
            }
        }
        while (tails.TryPop(out var tail)) right = Term.List(right, tail);

        return right;
    }

    private async ValueTask<Term> Replace(Term source, Term position, Term data)
    {
        var pair = source switch
        {
            BitString { IsBinary: true } => Pair(await Bif(N.SplitBinary, source, position)),
            Cons or Nil => await Split(Nil.Value, source, position),
            _ => throw Clause(
                N.SplitList,
                SplitListLine,
                source,
                position
            )
        };
        var skip = (Integer)await Bif(N.IolistSize, data);
        Term rest = await Skip(pair.Items[1], skip);

        return await Bif(N.IolistToBinary, new Cons(pair.Items[0], new Cons(data, rest)));
    }
}
