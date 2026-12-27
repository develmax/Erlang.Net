// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.GbTreeNames;

namespace Erlang;

internal static class GbMutation
{
    // A successful insertion normally only copies its search path. Once
    // floor((size+1)^2 / 2^depth) hits zero at a new leaf, propagate counts
    // upwards until the first overweight subtree is rebuilt.
    internal static Term Change(
        ProcessContext context,
        TupleTerm tree,
        Term key,
        Term? value,
        bool dictionary,
        GbChange operation,
        GbMutationFrames frames
    )
    {
        Term originalSize = tree.Items[0];
        Term root = tree.Items[1];
        var path = new List<(GbNode Node, bool Left)>();
        while (GbNode.TryRead(root, dictionary, out GbNode node))
        {
            int order = TermOrder.Compare(key, node.Key);
            if (order == 0)
                break;
            path.Add((node, order < 0));
            root = order < 0 ? node.Left : node.Right;
        }

        bool found = GbNode.TryRead(root, dictionary, out GbNode current);
        bool insert = operation == GbChange.Insert;
        if (insert ? !GbNode.IsEnd(root) : !found)
            throw Failed(
                context,
                frames,
                path,
                operation,
                key,
                value,
                root
            );

        Term size;
        Term changed;
        BigInteger height = 0;
        int count = 1;
        if (insert)
        {
            BigInteger nextSize = ((Integer)originalSize).Value + 1;
            size = new Integer(nextSize);
            changed = new GbNode(
                key,
                value,
                GbNode.End,
                GbNode.End
            ).Build(GbNode.End, GbNode.End);
            if ((nextSize * nextSize >> path.Count).IsZero)
                height = 1;
        }
        else if (operation == GbChange.Update)
        {
            size = originalSize;
            changed = new GbNode(
                key,
                value,
                current.Left,
                current.Right
            ).Build(current.Left, current.Right);
        }
        else
        {
            size = Decrement(originalSize);
            changed = Merge(current, dictionary);
        }

        for (int i = path.Count - 1; i >= 0; i--)
        {
            var (parent, left) = path[i];
            changed = parent.Replace(left, changed);
            if (height.IsZero)
                continue;
            var (otherHeight, otherCount) = Count(left ? parent.Right : parent.Left, dictionary);
            height = BigInteger.Max(height, otherHeight) << 1;
            count += otherCount + 1;
            if (height > (BigInteger)count * count)
            {
                changed = GbBalance.Rebuild(changed, count, dictionary);
                height = 0;
            }
        }

        // A forged size can propagate an unresolved height and node count
        // all the way to the public insert wrapper.
        if (!height.IsZero)
            changed = Term.Tuple(changed, new Integer(height), Term.I(count));
        var result = Term.Tuple(size, changed);

        return operation == GbChange.Take ? Term.Tuple(current.Value!, result) : result;
    }

    private static ErlangException Failed(
        ProcessContext context,
        GbMutationFrames frames,
        List<(GbNode Node, bool Left)> path,
        GbChange operation,
        Term key,
        Term? value,
        Term node
    )
    {
        using var caller = frames.Caller.Enter(context);
        var pending = new Stack<IDisposable>();
        try
        {
            foreach (var step in path)
                pending.Push((step.Left ? frames.Left : frames.Right).Enter(context));

            return operation == GbChange.Insert
                ? frames.Failure.Error(context, Term.Tuple(Term.A(KeyExists), key))
                : frames.Failure.Clause(context, operation == GbChange.Update ? [key, value!, node] : [key, node]);
        }
        finally
        {
            while (pending.TryPop(out var scope))
                scope.Dispose();
        }
    }

    private static (BigInteger Height, int Count) Count(Term root, bool dictionary)
    {
        int height = 0;
        int count = 0;
        var stack = new Stack<(Term Root, int Depth)>();
        stack.Push((root, 0));
        while (stack.TryPop(out var next))
        {
            if (GbNode.IsEnd(next.Root))
                continue;
            if (!GbNode.TryRead(next.Root, dictionary, out GbNode node))
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
            height = Math.Max(height, next.Depth);
            count++;
            stack.Push((node.Left, next.Depth + 1));
            stack.Push((node.Right, next.Depth + 1));
        }

        return (BigInteger.One << height, count);
    }

    internal static Term Decrement(Term size) => size switch
    {
        Integer integer => new Integer(integer.Value - 1),
        FloatTerm number => new FloatTerm(number.Value - 1),
        _ => throw new ErlangException(ErlangErrorReasons.BadArithmetic)
    };

    private static Term Merge(GbNode node, bool dictionary)
    {
        if (GbNode.IsEnd(node.Right))
            return node.Left;
        if (GbNode.IsEnd(node.Left))
            return node.Right;

        var (successor, right) = Pop(node.Right, dictionary, minimum: true);

        return successor.Build(node.Left, right);
    }

    internal static (GbNode Entry, Term Root) Pop(
        Term root,
        bool dictionary,
        bool minimum,
        ProcessContext? context = null,
        CollectionFrame? clause = null,
        CollectionFrame? pending = null
    )
    {
        var path = new Stack<GbNode>();
        while (GbNode.TryRead(root, dictionary, out GbNode node))
        {
            Term next = minimum ? node.Left : node.Right;
            if (GbNode.IsEnd(next))
            {
                Term changed = minimum ? node.Right : node.Left;
                while (path.TryPop(out GbNode parent))
                    changed = parent.Replace(minimum, changed);

                return (node, changed);
            }
            path.Push(node);
            root = next;
        }

        if (context is null || clause is null)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        using var caller = path.Count == 0 ? null : pending?.Enter(context);

        throw clause.Clause(context, [root]);
    }
}
