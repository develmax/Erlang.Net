// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;
using static Erlang.SofsRows;

namespace Erlang;

internal static class SofsRelations
{
    internal static Term Apply(SofsCall call)
    {
        if (call.Name == RelToFam && (!SofsValue.TryRead(call[0], out var alias) || alias.Ordered))
            throw new CollectionFrame(
                Module,
                InlineRelation,
                1,
                1266
            ).Clause(call.Context, call.Args);
        if (call.Name == Field)
            return GetField(call);
        if (call.Name is RelativeProduct or RelativeProductOne)
            return SofsProducts.Apply(call).Export();

        SofsValue first = call.Read(0);
        if (call.Arity > 1)
        {
            SofsValue second = call.Read(1);

            return call.Name switch
            {
                Extension => Extend(call, first, second).Export(),
                Composite => Compose(call, first, second).Export(),
                _ => GetImage(call, first, second).Export()
            };
        }
        if (first.Untyped)
            return call.Name == IsFunction ? CoreModules.Boolean(true) : call[0];

        var (domain, range) = ReadType(
            call,
            first,
            call.Name switch
            {
                RelToFam or RelationToFamily => 1271,
                Domain => 1293,
                RelationRange => 1315,
                Converse => 1503,
                StrictRelation => 1590,
                WeakRelation => 1622,
                IsFunction => 1702,
                _ => 1840
            }
        );

        Term data = first.Data;
        switch (call.Name)
        {
            case IsFunction:
                return CoreModules.Boolean(SofsConstruct.IsFunctional(first.Items));
            case RelToFam or RelationToFamily:
                return new SofsValue(Group(data), Term.Tuple(domain, Term.List(range))).Export();
            case Domain:
                return new SofsValue(Dom(data), domain).Export();
            case RelationRange:
                return new SofsValue(Ran(data), range).Export();
            case StrictRelation:
                return new SofsValue(Cons.From(first.Items.Where(static item =>
                {
                    var (x, y) = Pair(item);

                    return !x.NumericEquals(y);
                })), first.Kind).Export();
            case WeakRelation:
                Term unified = Unify(domain, range) ?? throw call.Error(1617);

                return new SofsValue(Reflexive(data), Term.Tuple(unified, unified)).Export();
            default:
                Term transposed = Transpose(data);
                if (call.Name == Inverse && (!SofsConstruct.IsFunctional(first.Items) || !SofsConstruct.IsFunctional(Cons.Items(transposed))))
                    throw call.Error(1837, BadFunction);

                return new SofsValue(transposed, Term.Tuple(range, domain)).Export();
        }
    }

    private static Term GetField(SofsCall call)
    {
        Term domain;
        Term range;
        using (call.At(1340).Enter(call.Context))
        {
            domain = Apply(call with { Name = Domain });
            range = Apply(call with { Name = RelationRange });
        }

        return SofsBasic.Apply(call with { Name = Union, Args = [domain, range] });
    }

    private static Term Reflexive(Term data)
    {
        // Keep the representative from the point at which the diagonal is
        // inserted, even if a domain contains e.g. both 1 and 1.0.
        IEnumerable<Term> Diagonals()
        {
            foreach (Term y in Cons.Items(SofsOrd.Merge(Ran(data), Dom(data), Difference)))
                yield return Term.Tuple(y, y);

            Term? last = null;
            bool found = false;
            foreach (var (x, y) in Rows(data))
            {
                if (last is not null && !last.NumericEquals(x))
                {
                    if (!found)
                        yield return Term.Tuple(last, last);
                    found = false;
                }
                last = x;
                if (found)
                    continue;
                int compare = x.CompareTo(y);
                if (compare < 0)
                    yield return Term.Tuple(x, x);
                found = compare <= 0;
            }
            if (last is not null && !found)
                yield return Term.Tuple(last, last);
        }

        return Cons.From(Cons.Items(data).Concat(Diagonals()).OrderBy(static pair => pair));
    }

    private static SofsValue GetImage(SofsCall call, SofsValue rel, SofsValue keys)
    {
        if (rel.Untyped)
            return rel;

        bool inverse = call.Name == InverseImage;
        var (domain, range) = ReadType(call, rel, inverse ? 1566 : 1534);
        if (!Match(inverse ? range : domain, keys.Kind))
            throw call.Mismatch(inverse ? 1563 : 1531);
        Term rows = inverse ? Transpose(rel.Data) : rel.Data;
        var values = Mark(keys.Data, rows).Where(static row => row.Included).Select(static row => row.Value);

        return SofsValue.Unique(values.Reverse(), inverse ? domain : range);
    }

    private static SofsValue Extend(SofsCall call, SofsValue rel, SofsValue keys)
    {
        if (!SofsValue.TryRead(call[2], out var constant))
            throw call.At(1647).Case(call.Context, Term.Tuple(rel.Kind, keys.Kind, CoreModules.Boolean(false)));
        if (rel.Untyped)
        {
            if (keys.Untyped || constant.Untyped)
                return rel;

            return new SofsValue(Nil.Value, Term.Tuple(keys.Kind, constant.Type));
        }

        var (domain, range) = ReadType(call, rel, 1671);
        if (!Match(domain, keys.Kind) || !Match(range, constant.Type))
            throw call.Mismatch(1651);

        Term missing = SofsOrd.Merge(keys.Data, Dom(rel.Data), Difference);
        Term extension = Cons.From(Cons.Items(missing).Select(item => Term.Tuple(item, constant.Data)));

        return new SofsValue(SofsOrd.Merge(rel.Data, extension, Union), rel.Kind);
    }

    private static SofsValue Compose(SofsCall call, SofsValue a, SofsValue b)
    {
        var (d1, r1) = ReadType(call, a, 1779);
        var (d2, r2) = ReadType(call, b, 1784);
        if (!Match(r1, d2))
            throw call.Mismatch(1796);
        if (a.Untyped || b.Untyped)
            return a.Untyped ? a : b;

        if (!SofsConstruct.IsFunctional(a.Items) || !SofsConstruct.IsFunctional(b.Items))
            throw call.Error(1794, BadFunction);
        var joined = MatchRows(Transpose(a.Data), b.Data).Select(static row => Term.Tuple(row.X, row.Y)).ToArray();
        if (joined.Length != a.Items.Count())
            throw call.Error(1794, BadFunction);

        return new SofsValue(Cons.From(joined.OrderBy(static row => row)), Term.Tuple(d1, r2));
    }
}
