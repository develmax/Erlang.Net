// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;
using static Erlang.SofsRows;

namespace Erlang;

internal static class SofsFamilies
{
    internal static bool IsFamilyType(Term type)
        => type is TupleTerm { Items.Count: PairArity } pair && pair.Items[1] is Cons { Tail: Nil };

    internal static (Term Domain, Term Member) FamilyType(SofsCall call, SofsValue family, int line)
    {
        if (!IsFamilyType(family.Kind))
            throw call.Error(line);
        var (domain, list) = Pair(family.Kind);

        return (domain, ((Cons)list).Head);
    }

    internal static Term Apply(SofsCall call)
    {
        if (call.Name == FamToRel && (!SofsValue.TryRead(call[0], out var alias) || alias.Ordered))
            throw new CollectionFrame(
                Module,
                InlineFamily,
                1,
                2436
            ).Clause(call.Context, call.Args);
        if (call.Name == FamilyField)
            return FieldOf(call);
        if (call.Arity == 2)
            return Combine(call);

        var family = call.Read(0);
        if (family.Untyped && call.Name != IntersectionOfFamily)
            return call[0];

        int line = call.Name switch
        {
            FamToRel or FamilyToRelation => 2441,
            UnionOfFamily => 2506,
            IntersectionOfFamily => 2535,
            FamilyUnion => 2564,
            FamilyIntersection => 2601,
            FamilyDomain => 2628,
            _ => 2655
        };
        var (domain, member) = FamilyType(call, family, line);
        var rows = Rows(family.Data);
        switch (call.Name)
        {
            case FamToRel or FamilyToRelation:
                var entries = from row in rows from element in Cons.Items(row.Y) select Term.Tuple(row.X, element);

                return new SofsValue(Cons.From(entries), Term.Tuple(domain, member)).Export();
            case UnionOfFamily:
                var lists = rows.Select(static entry => entry.Y).Reverse().OrderBy(static set => set);

                return new SofsValue(SofsOrd.Flatten(Cons.From(lists)), member).Export();
            case IntersectionOfFamily:
                if (family.IsEmpty)
                    throw call.Error(2533);

                return new SofsValue(SofsOrd.Common(Cons.From(rows.Select(static entry => entry.Y).Reverse())), member).Export();
            case FamilyDomain or FamilyRange:
                if (member is Atom { Name: AnyType })
                    return call[0];
                if (!BinaryType(member))
                    throw call.Error(line);

                var (first, second) = Pair(member);
                bool left = call.Name == FamilyDomain;

                return Rewrite(
                    family,
                    domain,
                    left ? first : second,
                    left ? Dom : Ran
                ).Export();
            default:
                if (member is not Cons { Tail: Nil } nested)
                    throw call.Error(line);

                Term Intersect(Term sets) => sets is Nil ? throw call.Error(2598) : SofsOrd.Common(sets);

                return Rewrite(
                    family,
                    domain,
                    nested.Head,
                    call.Name == FamilyUnion ? SofsOrd.Flatten : Intersect
                ).Export();
        }
    }

    private static SofsValue Rewrite(
        SofsValue family,
        Term domain,
        Term member,
        Func<Term, Term> map
    )
    {
        var rows = Rows(family.Data).Select(row => Term.Tuple(row.X, map(row.Y)));

        return new SofsValue(Cons.From(rows), Term.Tuple(domain, Term.List(member)));
    }

    private static Term FieldOf(SofsCall call)
    {
        Term domain;
        Term range;
        using (call.At(2680).Enter(call.Context))
        {
            domain = Apply(call with { Name = FamilyDomain });
            range = Apply(call with { Name = FamilyRange });
        }

        return Combine(call with { Name = FamilyUnion, Args = [domain, range] });
    }

    private static Term Combine(SofsCall call)
    {
        const string helper = CombineFamilyHelper;
        if (!SofsValue.TryRead(call[0], out var left) || left.Ordered || !SofsValue.TryRead(call[1], out var right) || right.Ordered)
        {
            // The failed helper's arguments include its local merge fun.
            // Preserve its reversed accumulator if the caught fun is called.
            string operation = call.Name;
            var function = new FunctionTerm(
                3,
                (_, arguments) =>
            {
                Term tail = Merge(arguments[0], arguments[1], operation);

                return ValueTask.FromResult(Cons.From(Cons.Items(arguments[2]).Reverse(), tail));
            }
            );

            throw new CollectionFrame(
                Module,
                helper,
                3,
                2752
            ).Clause(call.Context, [call[0], call[1], function]);
        }

        Term type = Unify(left.Kind, right.Kind) ?? throw call.Mismatch(2755);
        if (type is Atom { Name: AnyType })
            return call[0];
        if (!IsFamilyType(type))
            throw call.Error(2760);

        return new SofsValue(Merge(left.Data, right.Data, call.Name), type).Export();
    }

    private static Term Merge(Term left, Term right, string name)
    {
        var result = new List<Term>();
        while (left is Cons a && right is Cons b)
        {
            var (x, xs) = Pair(a.Head);
            var (y, ys) = Pair(b.Head);
            int order = x.CompareTo(y);
            if (order == 0)
            {
                string op = name switch
                {
                    FamilyUnion => Union,
                    FamilyIntersection => Intersection,
                    _ => Difference
                };
                result.Add(Term.Tuple(x, SofsOrd.Merge(xs, ys, op)));
            }
            else if (order > 0 && name == FamilyUnion)
                result.Add(b.Head);
            else if (order < 0 && name != FamilyIntersection)
                result.Add(a.Head);

            if (order <= 0)
                left = a.Tail;
            if (order >= 0)
                right = b.Tail;
        }

        Term rest = name == FamilyIntersection ? Nil.Value : left is Nil && name == FamilyUnion ? right : left;

        return Cons.From(result, rest);
    }
}
