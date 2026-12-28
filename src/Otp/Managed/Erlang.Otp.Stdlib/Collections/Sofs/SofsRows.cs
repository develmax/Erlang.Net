// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;

namespace Erlang;

internal static class SofsRows
{
    internal static (Term X, Term Y) Pair(Term value)
    {
        if (value is not TupleTerm { Items.Count: PairArity } pair)
            throw Invalid();

        return (pair.Items[0], pair.Items[1]);
    }

    internal static bool BinaryType(Term type) => type is TupleTerm { Items.Count: PairArity };

    internal static (Term Domain, Term Range) ReadType(SofsCall call, SofsValue set, int line)
    {
        if (set.Untyped)
            return (Wildcard, Wildcard);
        if (!BinaryType(set.Kind))
            throw call.Error(line);

        return Pair(set.Kind);
    }

    internal static IEnumerable<(Term X, Term Y)> Rows(Term list) => Cons.Items(list).Select(Pair);

    internal static Term Dom(Term list)
    {
        IEnumerable<Term> Keys()
        {
            Term? last = null;
            foreach (var (x, _) in Rows(list))
            {
                if (last is not null && last.NumericEquals(x))
                    continue;
                last = x;
                yield return x;
            }
        }

        return Cons.From(Keys());
    }

    internal static Term Ran(Term list) => Unique(Rows(list).Select(static row => row.Y).Reverse());

    internal static Term Transpose(Term list)
        => Cons.From(Rows(list).Select(static row => Term.Tuple(row.Y, row.X)).Reverse().OrderBy(static pair => pair));

    internal static IEnumerable<(Term Key, List<Term> Values)> Groups(IEnumerable<(Term X, Term Y)> rows)
    {
        Term? last = null;
        var members = new List<Term>();
        foreach (var (x, y) in rows)
        {
            if (last is not null && !last.NumericEquals(x))
            {
                yield return (last, members);
                members = [];
                last = null;
            }
            last ??= x;
            members.Add(y);
        }
        if (last is not null)
            yield return (last, members);
    }

    internal static Term Group(Term list)
        => Cons.From(Groups(Rows(list)).Select(static entry => Term.Tuple(entry.Key, Cons.From(entry.Values))));

    // Inputs ordered by key. Each matched key contributes every pair of
    // possible values, in the same order as relprod1/5.
    internal static IEnumerable<(Term X, Term Y)> MatchRows(Term left, Term right)
    {
        using var a = Groups(Rows(left)).GetEnumerator();
        using var b = Groups(Rows(right)).GetEnumerator();
        bool hasA = a.MoveNext();
        bool hasB = b.MoveNext();
        while (hasA && hasB)
        {
            int order = a.Current.Key.CompareTo(b.Current.Key);
            if (order == 0)
            {
                foreach (Term x in a.Current.Values)
                {
                    foreach (Term y in b.Current.Values)
                        yield return (x, y);
                }
            }
            if (order <= 0)
                hasA = a.MoveNext();
            if (order >= 0)
                hasB = b.MoveNext();
        }
    }

    internal static Term Relprod(Term left, Term right)
        => Unique(MatchRows(left, right).Select(static pair => Term.Tuple(pair.X, pair.Y)).Reverse());

    internal static Term Indexed(Term data, int index)
    {
        var keyed = Cons.Items(data).Select(tuple => Term.Tuple(FieldAt(tuple, index), tuple));

        return Cons.From(index == 0 ? keyed : keyed.OrderBy(static pair => pair));
    }

    internal static Term FieldAt(Term entry, int index)
        => entry is TupleTerm tuple && index >= 0 && index < tuple.Items.Count ? tuple.Items[index] : throw Invalid();

    internal static IEnumerable<(Term Value, bool Included)> Mark(Term keys, Term rows)
    {
        foreach (var (x, y) in Rows(rows))
        {
            while (keys is Cons current && current.Head.CompareTo(x) < 0)
                keys = current.Tail;
            yield return (y, keys is Cons key && key.Head.NumericEquals(x));
        }
    }
}
