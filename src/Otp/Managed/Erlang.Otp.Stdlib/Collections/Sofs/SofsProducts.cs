// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;
using static Erlang.SofsRows;

namespace Erlang;

internal static class SofsProducts
{
    internal static SofsValue Apply(SofsCall call)
    {
        switch (call.Name)
        {
            case Join:
                return Equijoin(call);
            case MultipleRelativeProduct:
                return Multiple(call);
            case RelativeProductOne:
                return Simple(call, call.Read(0), call.Read(1));
        }

        if (call.Arity == 2 && SofsValue.TryRead(call[0], out var left) && !left.Ordered)
        {
            call.Read(1);
            Term converse;
            using (call.At(1423).Enter(call.Context))
                converse = SofsRelations.Apply(call with { Name = Converse, Args = [call[0]] });

            return Apply(call with { Name = RelativeProductOne, Args = [converse, call[1]] });
        }

        Term list = call[0] is TupleTerm tuple ? Cons.From(tuple.Items) : call[0];
        if (list is not (Cons or Nil))
            throw call.Clause();

        int line = call.Arity == 1 ? 1369 : 1436;
        bool empty = false;
        if (call.Arity == 2)
        {
            var tail = call.Read(1);
            ReadType(call, tail, 1432);
            empty = tail.Untyped || tail.IsEmpty;
        }
        if (list is Nil)
            throw call.Error(line);

        Term domain = Wildcard;
        var ranges = new List<Term>();
        var relations = new List<SofsValue>();
        bool unknown = false;
        Term rest = list;
        while (rest is Cons cell)
        {
            if (!SofsValue.TryRead(cell.Head, out var set) || set.Ordered)
                break;
            if (set.Untyped)
                unknown = true;
            else
            {
                var (d, r) = ReadType(call, set, line);
                domain = Unify(d, domain) ?? throw call.Mismatch(line);
                ranges.Add(r);
            }
            empty |= set.IsEmpty;
            relations.Add(set);
            rest = cell.Tail;
        }
        if (rest is not Nil)
        {
            using var caller = call.At(call.Arity == 1 ? 1367 : 1434).Enter(call.Context);
            using var nested = new CollectionFrame(
                Module,
                ManyProductHelper,
                4,
                3515
            ).Enter(call.Context);

            throw new CollectionFrame(
                Module,
                DomainTypeHelper,
                2,
                3556
            ).Clause(call.Context, [rest, domain]);
        }

        var result = unknown || domain is Atom { Name: AnyType }
            ? SofsValue.Empty
            : new SofsValue(empty ? Nil.Value : Combine(relations), Term.Tuple(domain, new TupleTerm(ranges)));
        if (call.Arity == 1)
            return result;
        using (call.At(1434).Enter(call.Context))
            return Apply(call with { Args = [result.Export(), call[1]] });
    }

    private static Term Combine(List<SofsValue> relations)
    {
        // Retain the original domain representative at each step. Joining
        // value lists separately would replace it with a group key.
        Term result = Cons.From(Rows(relations[0].Data).Select(static row => Term.Tuple(row.X, Term.Tuple(row.Y))));
        for (int i = 1; i < relations.Count; i++)
        {
            var rows = MatchRows(Indexed(result, 0), relations[i].Data).Select(static row =>
            {
                var (x, values) = Pair(row.X);

                return Term.Tuple(x, new TupleTerm(((TupleTerm)values).Items.Append(row.Y)));
            });
            result = Unique(rows.Reverse());
        }

        return result;
    }

    private static SofsValue Simple(SofsCall call, SofsValue first, SofsValue second)
    {
        var (d1, r1) = ReadType(call, first, 1467);
        var (d2, r2) = ReadType(call, second, 1472);
        if (!Match(d1, d2))
            throw call.Mismatch(1478);
        if (d1 is Atom { Name: AnyType } || d2 is Atom { Name: AnyType })
            return d1 is Atom { Name: AnyType } ? first : second;

        return new SofsValue(Relprod(first.Data, second.Data), Term.Tuple(r1, r2));
    }

    private static SofsValue Equijoin(SofsCall call)
    {
        var left = call.Read(0);
        var right = call.Read(2);
        if (call[1] is not Integer a || call[3] is not Integer b)
            throw call.Clause();

        static bool ValidIndex(SofsValue value, Integer n)
            => value.Untyped || value.Kind is TupleTerm tuple && n.Value >= 1 && n.Value <= tuple.Items.Count;

        if (!ValidIndex(left, a) || !ValidIndex(right, b))
            throw call.Error(2379);
        if (left.Untyped || right.Untyped)
            return left.Untyped ? left : right;

        int i = (int)a.Value - 1;
        int j = (int)b.Value - 1;

        TupleTerm CombineRows(Term x, Term y)
        {
            if (x is not TupleTerm first || y is not TupleTerm second)
                throw Invalid();

            return new TupleTerm(first.Items.Concat(second.Items.Where((_, index) => index != j)));
        }

        var pairs = MatchRows(Indexed(left.Data, i), Indexed(right.Data, j));
        var joined = pairs.Select(pair => CombineRows(pair.X, pair.Y)).Reverse().OrderBy(static row => row);

        return new SofsValue(Cons.From(joined), CombineRows(left.Kind, right.Kind));
    }

    private static SofsValue Multiple(SofsCall call)
    {
        if (call[0] is not TupleTerm tuple)
            throw call.Clause();
        var source = call.Read(1);
        if (source.Untyped)
            return SofsValue.Empty;
        if (source.Kind is not TupleTerm fields || fields.Items.Count != tuple.Items.Count)
            throw call.Error(2353);

        var products = new List<Term>();
        using (call.At(2350).Enter(call.Context))
        {
            var frames = new Stack<IDisposable>();
            try
            {
                for (int i = 0; i < fields.Items.Count; i++)
                {
                    Term target = tuple.Items[i];
                    if (!SofsValue.TryRead(target, out var set) || set.Ordered)
                        throw new CollectionFrame(
                            Module,
                            MultipleProductHelper,
                            3,
                            3925
                        ).Clause(call.Context, [Cons.From(tuple.Items.Skip(i)), Term.I(i + 1), call[1]]);

                    var indexed = new SofsValue(Indexed(source.Data, i), Term.Tuple(fields.Items[i], source.Kind));
                    using (new CollectionFrame(
                        Module,
                        MultipleProductHelper,
                        3,
                        3927
                    ).Enter(call.Context))
                        products.Add(Simple(call with { Name = RelativeProductOne }, indexed, set).Export());
                    frames.Push(new CollectionFrame(
                        Module,
                        MultipleProductHelper,
                        3,
                        3928
                    ).Enter(call.Context));
                }
            }
            finally
            {
                while (frames.TryPop(out var frame))
                    frame.Dispose();
            }
        }

        return Apply(call with { Name = RelativeProduct, Args = [Cons.From(products)] });
    }
}
