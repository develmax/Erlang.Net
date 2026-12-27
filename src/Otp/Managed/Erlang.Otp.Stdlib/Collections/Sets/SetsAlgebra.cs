// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sets.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SetsModule;
using static Erlang.SetsNames;

namespace Erlang;

internal static class SetsAlgebra
{
    internal static async ValueTask<Term> Many(ProcessContext context, string operation, Term list)
    {
        bool union = operation == Union;
        if (union && list is Nil)
            return new MapTerm([]);
        if (list is not Cons first || first.Tail is not (Cons or Nil))
            throw (union ? SetsFrames.UnionClause : SetsFrames.IntersectionClause).Clause(context, [list]);

        Term result = first.Head;
        Term rest = first.Tail;
        var frame = union ? SetsFrames.UnionHead : SetsFrames.IntersectionHead;
        while (rest is Cons next)
        {
            await context.ReduceAsync();
            using (frame.Enter(context))
                result = await Combine(
                    context,
                    operation,
                    result,
                    next.Head
                );
            frame = union ? SetsFrames.UnionNext : SetsFrames.IntersectionNext;
            rest = next.Tail;
        }
        if (rest is not Nil)
            throw (union ? SetsFrames.UnionTail : SetsFrames.IntersectionTail).Clause(context, [result, rest]);

        return result;
    }

    internal static async ValueTask<Term> Combine(
        ProcessContext context,
        string operation,
        Term left,
        Term right
    )
    {
        if (operation == IsSubset)
            return await CompareElements(
                context,
                left,
                right,
                subset: true
            );
        if (operation == Subtract)
            return await Select(
                context,
                left,
                right,
                intersect: false
            );
        if (operation == Union && left is MapTerm && right is MapTerm)
            return MapOperations.Merge(left, right, context.Runtime);

        var frame = operation switch
        {
            IsEqual => SetsFrames.EqualSizes,
            IsDisjoint => SetsFrames.DisjointSizes,
            Union => SetsFrames.UnionSizes,
            _ => SetsFrames.IntersectionSizes
        };
        Term leftSize;
        Term rightSize;
        using (frame.Enter(context))
        {
            leftSize = Count(context, left);
            rightSize = Count(context, right);
        }
        if (operation == IsEqual)
        {
            if (!leftSize.Equals(rightSize))
                return CoreModules.Boolean(false);
            if (left.Equals(right))
                return CoreModules.Boolean(true);

            var first = await FromKeys(context, await AsList(context, left));
            var second = await FromKeys(context, await AsList(context, right));

            return CoreModules.Boolean(first.Equals(second));
        }

        // On equal sizes OTP folds/filters the right operand. The choice
        // determines both the representation and the observable bucket order.
        bool leftSmaller = TermOrder.Compare(leftSize, rightSize) < 0;
        Term smaller = leftSmaller ? left : right;
        Term larger = leftSmaller ? right : left;
        if (operation == IsDisjoint)
            return await CompareElements(
                context,
                smaller,
                larger,
                subset: false
            );
        if (operation == Intersection)
            return await Select(
                context,
                smaller,
                larger,
                intersect: true
            );

        if (larger is MapTerm)
        {
            var keys = await FromKeys(context, await AsList(context, smaller));

            return MapOperations.Merge(larger, keys, context.Runtime);
        }

        foreach (var item in Elements(context, smaller))
        {
            await context.ReduceAsync();
            larger = Add(context, item, larger);
        }

        return larger;
    }

    private static async ValueTask<Term> CompareElements(
        ProcessContext context,
        Term source,
        Term reference,
        bool subset
    )
    {
        if (!IsRepresentation(source))
        {
            var predicate = new FunctionTerm(
                2,
                (execution, args) => ValueTask.FromResult<Term>(
                CoreModules.Boolean(args[1].Equals(CoreModules.Boolean(true))
                    && Contains((ProcessContext)execution, args[0], reference)))
            );

            throw SetsFrames.FoldClause.Clause(context, [predicate, CoreModules.Boolean(true), source]);
        }
        if (subset && source is MapTerm left && reference is MapTerm right && left.Entries.Count > right.Entries.Count)
            return CoreModules.Boolean(false);

        bool bothMaps = source is MapTerm && reference is MapTerm;
        bool match = true;
        using var segments = source is MapTerm ? null : SetsFrames.FoldSegments.Enter(context);
        using var segment = source is MapTerm ? null : SetsFrames.FoldSegment.Enter(context);
        using var bucket = source is MapTerm ? SetsFrames.MapFold.Enter(context) : SetsFrames.FoldBucket.Enter(context);
        foreach (Term item in Elements(context, source))
        {
            await context.ReduceAsync();
            match = match && Contains(context, item, reference) == subset;
            if (!match && bothMaps)
                break;
        }

        return CoreModules.Boolean(match);
    }

    private static async ValueTask<Term> Select(
        ProcessContext context,
        Term source,
        Term reference,
        bool intersect
    )
    {
        if (source is MapTerm map && reference is MapTerm other)
            return await SelectMaps(
                context,
                map,
                other,
                intersect
            );

        bool Keep(Term item) => Contains(context, item, reference) == intersect;
        if (source is MapTerm)
        {
            using var filter = SetsFrames.MapFilter.Enter(context);
            using var predicate = SetsFrames.MapPredicate.Enter(context);
            using var subtract = intersect ? null : SetsFrames.SubtractPredicate.Enter(context);
            var keys = new List<Term>();
            foreach (Term item in Elements(context, source))
            {
                await context.ReduceAsync();
                if (Keep(item))
                    keys.Add(item);
            }

            return Canonical(context, keys);
        }
        if (!LinearHash.Is(source, Record))
        {
            var predicate = new FunctionTerm(
                1,
                (execution, args) => ValueTask.FromResult<Term>(
                CoreModules.Boolean(!Contains((ProcessContext)execution, args[0], reference)))
            );

            throw SetsFrames.FilterClause.Clause(context, [predicate, source]);
        }

        using var set = SetsFrames.FilterSet.Enter(context);
        using var segments = SetsFrames.FilterSegments.Enter(context);
        using var buckets = SetsFrames.FilterBuckets.Enter(context);
        using var bucket = SetsFrames.FilterBucket.Enter(context);
        using var negation = intersect ? null : SetsFrames.SubtractPredicate.Enter(context);

        return await LinearHash.Rewrite(
            context,
            (TupleTerm)source,
            item => ValueTask.FromResult<Term?>(Keep(item) ? item : null),
            reverseBuckets: true,
            filter: true
        );
    }

    private static async ValueTask<Term> SelectMaps(
        ProcessContext context,
        MapTerm source,
        MapTerm reference,
        bool intersect
    )
    {
        // For a small subtrahend OTP removes its keys directly. Otherwise
        // reaching the three-quarter threshold switches from building a new
        // set to deleting keys, retaining even arbitrary map values.
        if (!intersect && reference.Entries.Count <= source.Entries.Count / KeepDenominator)
        {
            if (reference.Entries.Count == 0)
                return source;

            return MapOperations.SelectKeys(Cons.From(Elements(context, reference)), source, keep: false);
        }

        int threshold = (int)((long)source.Entries.Count * KeepNumerator / KeepDenominator);
        var kept = new List<KeyValuePair<Term, Term>>();
        foreach (var entry in MapIteration.Entries(source, context.Runtime))
        {
            await context.ReduceAsync();
            if (reference.TryGet(entry.Key, out _) == intersect)
                kept.Add(entry);
        }
        if (kept.Count == source.Entries.Count)
            return source;
        if (kept.Count >= threshold)
            return new MapTerm(kept);

        return Canonical(context, kept.AsEnumerable().Reverse().Select(entry => entry.Key));
    }
}
