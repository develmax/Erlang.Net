// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sets.erl and dict.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.

using System.Numerics;
using static Erlang.LinearHashLayout;

namespace Erlang;

// The version-1 set and dict have the same record layout and split/merge rules.
// Keep the caller's tuple as the state. In particular, do not normalize the
// bucket order, the number of active slots or user-visible record fields.
internal static class LinearHash
{
    internal static TupleTerm Empty(string tag)
    {
        var empty = new TupleTerm(Enumerable.Repeat<Term>(Nil.Value, SegmentSize));

        return Term.Tuple(
            Term.A(tag),
            Term.I(0),
            Term.I(SegmentSize),
            Term.I(SegmentSize),
            Term.I(SegmentSize / SplitFactor),
            Term.I(SegmentSize * ExpandLoad),
            Term.I(SegmentSize * ContractLoad),
            empty,
            Term.Tuple(empty)
        );
    }

    internal static bool Is(Term value, string tag)
        => value is TupleTerm { Items.Count: RecordArity } tuple && tuple.Items[Tag] is Atom atom && atom.Name == tag;

    private static BigInteger Number(Term term) => term is Integer number
        ? number.Value : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private static int SlotIndex(BigInteger number) => number > 0 && number <= int.MaxValue
        ? (int)number : throw new ErlangException(ErlangErrorReasons.BadArgument);

    private static int Hash(Term key, Term capacity)
    {
        if (capacity is not Integer range || range.Value <= 0 || range.Value > uint.MaxValue)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return SlotIndex(ErlangPortableHash.Phash(key, (uint)range.Value));
    }

    internal static int Slot(TupleTerm table, Term key)
    {
        int slot = Hash(key, table.Items[Capacity]);

        return TermOrder.Compare(Term.I(slot), table.Items[Active]) > 0
            ? SlotIndex(slot - Number(table.Items[BuddyOffset])) : slot;
    }

    internal static TupleTerm Tuple(Term value)
        => value as TupleTerm ?? throw new ErlangException(ErlangErrorReasons.BadArgument);

    private static Term At(TupleTerm tuple, int index)
        => (uint)index < (uint)tuple.Items.Count ? tuple.Items[index] : throw new ErlangException(ErlangErrorReasons.BadArgument);

    private static TupleTerm Replace(TupleTerm tuple, int index, Term value)
    {
        _ = At(tuple, index);
        var items = tuple.Items.ToArray();
        items[index] = value;

        return new TupleTerm(items);
    }

    private static Term Read(TupleTerm segments, int slot)
        => At(Tuple(At(segments, (slot - 1) / SegmentSize)), (slot - 1) % SegmentSize);

    internal static Term Bucket(TupleTerm table, int slot)
        => Read(Tuple(table.Items[Segments]), slot);

    private static TupleTerm Put(TupleTerm segments, int slot, Term bucket)
    {
        int index = (slot - 1) / SegmentSize;
        var segment = Tuple(At(segments, index));

        return Replace(segments, index, Replace(segment, (slot - 1) % SegmentSize, bucket));
    }

    internal static TupleTerm PutBucket(TupleTerm table, int slot, Term bucket)
        => Replace(table, Segments, Put(Tuple(table.Items[Segments]), slot, bucket));

    internal static IEnumerable<Term> FoldBuckets(TupleTerm table)
    {
        var segments = Tuple(table.Items[Segments]).Items;
        for (int i = segments.Count - 1; i >= 0; i--)
        {
            var segment = Tuple(segments[i]).Items;
            for (int j = segment.Count - 1; j >= 0; j--)
                yield return segment[j];
        }
    }

    private static void Resize(Term[] fields, int active, TupleTerm segments)
    {
        fields[Active] = Term.I(active);
        fields[ExpandSize] = Term.I((long)active * ExpandLoad);
        fields[ContractSize] = Term.I((long)active * ContractLoad);
        fields[Segments] = segments;
    }

    internal static TupleTerm Expand(TupleTerm table, int inserted, Func<Term, Term> key)
    {
        var fields = table.Items.ToArray();
        fields[Size] = new Integer(Number(fields[Size]) + inserted);
        if (TermOrder.Compare(fields[Size], fields[ExpandSize]) <= 0)
            return new TupleTerm(fields);

        var segments = Tuple(fields[Segments]);
        if (fields[Active].Equals(fields[Capacity]))
        {
            fields[Capacity] = new Integer(Number(fields[Capacity]) * SplitFactor);
            fields[BuddyOffset] = new Integer(Number(fields[BuddyOffset]) * SplitFactor);
            segments = new TupleTerm(segments.Items.Concat(Enumerable.Repeat(fields[EmptySegment], segments.Items.Count)));
        }

        int upper = SlotIndex(Number(fields[Active]) + 1);
        int lower = SlotIndex(upper - Number(fields[BuddyOffset]));
        var low = new List<Term>();
        var high = new List<Term>();
        foreach (var entry in Cons.Items(Read(segments, lower)))
        {
            int slot = Hash(key(entry), fields[Capacity]);
            if (slot == lower)
                low.Add(entry);
            else if (slot == upper)
                high.Add(entry);
            else
                throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), Term.I(slot)));
        }
        segments = Put(segments, lower, Cons.From(low));
        segments = Put(segments, upper, Cons.From(high));
        Resize(fields, upper, segments);

        return new TupleTerm(fields);
    }

    // Even bulk deletion contracts at most one slot per call.
    internal static TupleTerm Contract(TupleTerm table, int removed)
    {
        var fields = table.Items.ToArray();
        fields[Size] = new Integer(Number(fields[Size]) - removed);
        if (TermOrder.Compare(fields[Size], fields[ContractSize]) >= 0
            || TermOrder.Compare(fields[Active], Term.I(SegmentSize)) <= 0)
            return new TupleTerm(fields);

        int upper = SlotIndex(Number(fields[Active]));
        int lower = SlotIndex(upper - Number(fields[BuddyOffset]));
        var segments = Tuple(fields[Segments]);
        Term merged = Cons.From(Cons.Items(Read(segments, lower)), Read(segments, upper));
        segments = Put(segments, lower, merged);
        segments = Put(segments, upper, Nil.Value);
        int active = upper - 1;
        if (fields[BuddyOffset].Equals(Term.I(active)))
        {
            fields[Capacity] = new Integer(Number(fields[Capacity]) / SplitFactor);
            fields[BuddyOffset] = new Integer(Number(fields[BuddyOffset]) / SplitFactor);
            segments = new TupleTerm(segments.Items.Take(segments.Items.Count / SplitFactor));
        }
        Resize(fields, active, segments);

        return new TupleTerm(fields);
    }

    // Filters walk ascending segments and buckets, in contrast to fold.
    // OTP sets keeps the cons-built accumulator. Dict reverses it back.
    internal static async ValueTask<TupleTerm> Rewrite(
        ProcessContext context,
        TupleTerm table,
        Func<Term, ValueTask<Term?>> transform,
        bool reverseBuckets,
        bool filter,
        Action<Term, Term, int>? finishBucket = null
    )
    {
        int removed = 0;
        var segments = Tuple(table.Items[Segments]).Items.ToArray();
        for (int i = 0; i < segments.Length; i++)
        {
            var segment = Tuple(segments[i]).Items.ToArray();
            for (int j = 0; j < segment.Length; j++)
            {
                Term rest = segment[j];
                Term reversed = Nil.Value;
                while (rest is Cons cell)
                {
                    await context.ReduceAsync();
                    if (await transform(cell.Head) is { } kept)
                        reversed = new Cons(kept, reversed);
                    else
                        removed++;
                    rest = cell.Tail;
                }

                finishBucket?.Invoke(rest, reversed, removed);
                if (rest is not Nil)
                    throw new ErlangException(ErlangErrorReasons.FunctionClause);
                segment[j] = reverseBuckets || reversed is Nil ? reversed : Cons.From(Cons.Items(reversed).Reverse());
            }
            segments[i] = new TupleTerm(segment);
        }
        var rewritten = Replace(table, Segments, new TupleTerm(segments));

        return filter ? Contract(rewritten, removed) : rewritten;
    }
}
