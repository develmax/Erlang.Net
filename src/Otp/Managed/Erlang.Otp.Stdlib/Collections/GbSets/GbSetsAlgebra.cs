// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_sets.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.GbTreeNames;
using static Erlang.GbSetsNames;
using static Erlang.GbSetsFrames;
using static Erlang.GbSetsModule;

namespace Erlang;

internal static class GbSetsAlgebra
{
    internal static async ValueTask<Term> Many(ProcessContext context, string operation, Term sets)
    {
        bool union = operation == Union;
        if (union && sets is Nil)
            return GbNode.EmptyTree;
        if (sets is not Cons first)
            throw (union ? UnionMany : IntersectionMany).Clause(context, [sets]);

        Term result = first.Head;
        Term rest = first.Tail;
        while (rest is Cons cell)
        {
            await context.ReduceAsync();
            using var caller = (union ? UnionCall : IntersectionCall).Enter(context);
            result = await Combine(
                context,
                operation,
                result,
                cell.Head
            );
            rest = cell.Tail;
        }
        if (rest is not Nil)
            throw (union ? UnionTail : IntersectionTail).Clause(context, [result, rest]);

        return result;
    }

    internal static async ValueTask<Term> Combine(
        ProcessContext context,
        string operation,
        Term left,
        Term right
    )
    {
        if (left is not TupleTerm { Items.Count: HeaderArity } first
            || right is not TupleTerm { Items.Count: HeaderArity } second)
            throw Clause(operation).Clause(context, [left, right]);

        Term firstSize = first.Items[0];
        Term secondSize = second.Items[0];
        if (operation == IsEqual)
        {
            if (!firstSize.Equals(secondSize))
                return CoreModules.Boolean(false);

            return await Equal(context, first.Items[1], second.Items[1]);
        }
        if (operation == IsDisjoint)
        {
            if (TermOrder.Compare(firstSize, secondSize) < 0)
                return await Disjoint(context, first.Items[1], second.Items[1]);

            return await Disjoint(context, second.Items[1], first.Items[1]);
        }
        bool symmetric = operation is Union or Intersection;
        if (firstSize is not Integer a || secondSize is not Integer b
            || !symmetric && (a.Value.Sign < 0 || b.Value.Sign < 0))
            throw Clause(operation).Clause(context, [left, right]);

        bool swap = symmetric && b.Value < a.Value;
        if (swap)
        {
            (first, second) = (second, first);
            (a, b) = (b, a);
        }

        Term ordered;
        using (FirstList(operation, swap).Enter(context))
            ordered = await Elements(context, first.Items[1]);
        if (!UseMerge(a.Value, b.Value))
            return await Search(
                context,
                operation,
                ordered,
                second
            );

        Term other;
        using (SecondList(operation, b.Value < SmallMergeLimit).Enter(context))
            other = await Elements(context, second.Items[1]);
        BigInteger size = operation == Union ? a.Value + b.Value : a.Value;

        return await Merge(
            context,
            operation,
            ordered,
            other,
            size
        );
    }

    private static CollectionFrame FirstList(string operation, bool swap) => operation switch
    {
        Union => swap ? UnionSwapped : UnionFirst,
        Intersection => swap ? IntersectionSwapped : IntersectionFirst,
        Difference => DifferenceFirst,
        _ => SubsetFirst
    };

    private static CollectionFrame SecondList(string operation, bool small) => operation switch
    {
        Union => small ? UnionSmall : UnionSecond,
        Intersection => small ? IntersectionSmall : IntersectionSecond,
        Difference => small ? DifferenceSmall : DifferenceSecond,
        _ => small ? SubsetSmall : SubsetSecond
    };

    private static bool UseMerge(BigInteger first, BigInteger second)
    {
        if (second < SmallMergeLimit)
            return true;
        double cost = Math.Round(SearchCost * BigInteger.Log(second), MidpointRounding.AwayFromZero);

        return second < first * new BigInteger(cost);
    }

    private static CollectionFrame Clause(string operation) => operation switch
    {
        Union => UnionClause,
        Intersection => IntersectionClause,
        IsEqual => EqualClause,
        IsDisjoint => DisjointClause,
        IsSubset => SubsetClause,
        _ => DifferenceClause
    };

    private static async ValueTask<Term> Equal(ProcessContext context, Term root, Term other)
    {
        Term rest;
        using (EqualCall.Enter(context))
            rest = await Elements(context, other);
        var path = new Stack<GbNode>();
        while (true)
        {
            while (GbNode.TryRead(root, false, out GbNode node))
            {
                path.Push(node);
                root = node.Left;
            }
            if (!GbNode.IsEnd(root))
            {
                using var call = EqualCall.Enter(context);

                throw EqualNode.Clause(context, [root, rest]);
            }
            if (!path.TryPop(out GbNode current))
                break;

            await context.ReduceAsync();
            if (rest is not Cons cell)
            {
                using var call = EqualCall.Enter(context);

                throw EqualLeft.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), rest));
            }
            if (!current.Key.NumericEquals(cell.Head))
                return CoreModules.Boolean(false);
            rest = cell.Tail;
            root = current.Right;
        }
        if (rest is not Nil)
            throw EqualCall.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.TryClause), rest));

        return CoreModules.Boolean(true);
    }

    private static async ValueTask<Term> Disjoint(ProcessContext context, Term first, Term second)
    {
        var stack = new Stack<(Term First, Term Second)>();
        stack.Push((first, second));
        while (stack.TryPop(out var pair))
        {
            await context.ReduceAsync();
            if (GbNode.IsEnd(pair.First) || GbNode.IsEnd(pair.Second))
                continue;
            if (!GbNode.TryRead(pair.First, false, out GbNode left) || !GbNode.TryRead(pair.Second, false, out GbNode right))
                throw DisjointNode.Clause(context, [pair.First, pair.Second]);

            int order = TermOrder.Compare(left.Key, right.Key);
            if (order == 0 || Member(context, left.Key, order < 0 ? right.Left : right.Right))
                return CoreModules.Boolean(false);
            if (order < 0)
            {
                stack.Push((left.Right, pair.Second));
                stack.Push((left.Left, right.Left));
            }
            else
            {
                stack.Push((left.Left, pair.Second));
                stack.Push((left.Right, right.Right));
            }
        }

        return CoreModules.Boolean(true);
    }

    private static async ValueTask<Term> Search(
        ProcessContext context,
        string operation,
        Term ordered,
        TupleTerm target
    )
    {
        int count = 0;
        Term reversed = Nil.Value;
        foreach (Term key in Cons.Items(ordered))
        {
            await context.ReduceAsync();
            bool present = Member(context, key, target.Items[1]);
            if (operation == Union)
            {
                if (!present)
                    target = InsertKey(context, key, target);
            }
            else if (operation == IsSubset)
            {
                if (!present)
                    return CoreModules.Boolean(false);
            }
            else if (present == (operation == Intersection))
            {
                reversed = new Cons(key, reversed);
                count++;
            }
        }

        return operation switch
        {
            Union => target,
            IsSubset => CoreModules.Boolean(true),
            _ => FromReversed(reversed, count)
        };
    }

    // OTP swaps the operands after consuming a smaller right-hand key on
    // symmetric merges. This determines which representative is retained for
    // numerically equal but exact-distinct keys such as 1 and 1.0.
    private static async ValueTask<Term> Merge(
        ProcessContext context,
        string operation,
        Term left,
        Term right,
        BigInteger size
    )
    {
        int count = 0;
        Term reversed = Nil.Value;

        void Push(Term key)
        {
            reversed = new Cons(key, reversed);
            count++;
        }

        while (left is Cons one && right is Cons two)
        {
            await context.ReduceAsync();
            int order = TermOrder.Compare(one.Head, two.Head);
            if (order < 0)
            {
                if (operation == IsSubset)
                    return CoreModules.Boolean(false);
                if (operation is Union or Difference)
                    Push(one.Head);
                left = one.Tail;
            }
            else if (order > 0)
            {
                if (operation == Union)
                    Push(two.Head);
                if (operation is Union or Intersection)
                    (left, right) = (two.Tail, left);
                else
                    right = two.Tail;
            }
            else
            {
                if (operation is Union or Intersection)
                    Push(one.Head);
                if (operation is Union or Difference)
                    size--;
                left = one.Tail;
                right = two.Tail;
            }
        }

        if (operation == IsSubset)
            return CoreModules.Boolean(left is Nil);
        if (operation is Union or Difference)
        {
            Term remaining = operation == Union && left is Nil ? right : left;
            foreach (Term item in Cons.Items(remaining))
            {
                await context.ReduceAsync();
                Push(item);
            }
        }

        // union_2 and difference_2 decrement the supplied sizes on equal
        // keys. A malformed header therefore changes the balancing count.
        if (operation is Union or Difference && size != count)
        {
            GbBalanceFrames frames = operation == Union
                ? left is Nil ? UnionLeftEmpty : UnionRightEmpty
                : left is Nil ? DifferenceLeftEmpty : DifferenceRightEmpty;

            return Term.Tuple(new Integer(size), GbBalance.Checked(
                context,
                reversed,
                size,
                false,
                frames,
                reverse: true
            ));
        }

        return FromReversed(reversed, count);
    }

    private static Term FromReversed(Term reversed, int count)
        => Term.Tuple(Term.I(count), GbBalance.Known(
            reversed,
            count,
            false,
            reverse: true
        ));
}
