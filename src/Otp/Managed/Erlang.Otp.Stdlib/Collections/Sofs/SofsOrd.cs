// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;

namespace Erlang;

// SOFS works on lists sorted with Erlang numeric comparison. Keep the
// actual winning representative: 1 == 1.0, but 1 =/= 1.0.
internal static class SofsOrd
{
    internal static IEnumerable<(Term Value, int Side)> Compare(Term left, Term right)
    {
        while (left is Cons first && right is Cons second)
        {
            int order = first.Head.CompareTo(second.Head);
            yield return (order > 0 ? second.Head : first.Head, order);
            if (order <= 0)
                left = first.Tail;
            if (order >= 0)
                right = second.Tail;
        }
        foreach (Term item in Cons.Items(left))
            yield return (item, -1);
        foreach (Term item in Cons.Items(right))
            yield return (item, 1);
    }

    internal static Term Merge(Term left, Term right, string operation)
    {
        IEnumerable<Term> Values()
        {
            foreach (var (value, side) in Compare(left, right))
            {
                if (operation switch
                {
                    Union => true,
                    Intersection => side == 0,
                    Difference => side < 0,
                    _ => side != 0
                })
                    yield return value;
            }
        }

        return Cons.From(Values());
    }

    internal static TupleTerm Partition(Term left, Term right, Term kind)
    {
        var onlyA = new List<Term>();
        var both = new List<Term>();
        var onlyB = new List<Term>();
        foreach (var (value, side) in Compare(left, right))
            (side < 0 ? onlyA : side > 0 ? onlyB : both).Add(value);

        TupleTerm Build(List<Term> values) => new SofsValue(Cons.From(values), kind).Export();

        return Term.Tuple(Build(onlyA), Build(both), Build(onlyB));
    }

    internal static Term Flatten(Term sets)
        => SofsTypes.Unique(Cons.Items(sets).Reverse().SelectMany(Cons.Items));

    internal static Term Common(Term sets)
    {
        if (sets is not Cons first)
            return Nil.Value;

        Term result = first.Head;
        foreach (Term values in Cons.Items(first.Tail))
        {
            if (result is Nil)
                break;
            result = Merge(values, result, Intersection);
        }

        return result;
    }

    internal static IEnumerable<Term> Cartesian(IReadOnlyList<SofsValue> sets)
    {
        if (sets.Any(static set => set.IsEmpty))
            yield break;

        Term[] positions = sets.Select(static set => set.Data).ToArray();
        while (true)
        {
            var fields = new Term[positions.Length];
            for (int i = 0; i < fields.Length; i++)
                fields[i] = positions[i] is Cons cell ? cell.Head : throw SofsTypes.Invalid();
            yield return new TupleTerm(fields);

            int next = positions.Length - 1;
            for (; next >= 0; next--)
            {
                positions[next] = ((Cons)positions[next]).Tail;
                if (positions[next] is not Nil)
                    break;
                positions[next] = sets[next].Data;
            }
            if (next < 0)
                yield break;
        }
    }
}
