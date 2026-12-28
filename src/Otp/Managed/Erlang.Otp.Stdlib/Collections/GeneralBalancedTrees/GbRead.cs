// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreeNames;

namespace Erlang;

internal static class GbRead
{
    internal static GbNode? Find(
        ProcessContext context,
        Term root,
        Term key,
        bool dictionary,
        CollectionFrame clause,
        bool required = false
    )
    {
        while (GbNode.TryRead(root, dictionary, out GbNode node))
        {
            int order = TermOrder.Compare(key, node.Key);
            if (order == 0)
                return node;
            root = order < 0 ? node.Left : node.Right;
        }
        if (required || !GbNode.IsEnd(root))
            throw clause.Clause(context, [key, root]);

        return null;
    }

    internal static GbNode? Neighbour(
        ProcessContext context,
        Term root,
        Term key,
        bool dictionary,
        bool smaller,
        CollectionFrame clause,
        CollectionFrame? pending = null
    )
    {
        GbNode? best = null;
        while (GbNode.TryRead(root, dictionary, out GbNode node))
        {
            int order = TermOrder.Compare(key, node.Key);
            if (smaller ? order > 0 : order < 0)
            {
                best = node;
                root = smaller ? node.Right : node.Left;
            }
            else
                root = smaller ? node.Left : node.Right;
        }
        if (!GbNode.IsEnd(root))
        {
            using var parent = best is null ? null : pending?.Enter(context);

            throw clause.Clause(context, [key, root]);
        }

        return best;
    }

    internal static async ValueTask<Term> List(
        ProcessContext context,
        Term root,
        bool dictionary,
        Func<GbNode, Term> project,
        CollectionFrame clause,
        CollectionFrame pending
    )
    {
        var path = new Stack<GbNode>();
        Term result = Nil.Value;
        while (true)
        {
            while (GbNode.TryRead(root, dictionary, out GbNode node))
            {
                await context.ReduceAsync();
                path.Push(node);
                root = node.Right;
            }

            if (!GbNode.IsEnd(root))
            {
                using var frame = path.Count == 0 ? null : pending.Enter(context);

                throw clause.Clause(context, [root, result]);
            }
            if (!path.TryPop(out GbNode current))
                return result;
            result = new Cons(project(current), result);
            root = current.Left;
        }
    }

    internal static Term IteratorStack(
        ProcessContext context,
        Term root,
        Term stack,
        Term? start,
        bool dictionary,
        bool reverse,
        CollectionFrame clause
    )
    {
        while (GbNode.TryRead(root, dictionary, out GbNode node))
        {
            int order = start is null ? 0 : TermOrder.Compare(node.Key, start);
            if (reverse ? order > 0 : order < 0)
                root = reverse ? node.Left : node.Right;
            else
            {
                stack = new Cons(root, stack);
                root = reverse ? node.Right : node.Left;
            }
        }

        if (!GbNode.IsEnd(root))
            throw clause.Clause(context, start is null ? [root, stack] : [start, root, stack]);

        return stack;
    }

    internal static GbNode Extreme(
        ProcessContext context,
        Term root,
        bool dictionary,
        bool minimum,
        CollectionFrame clause
    )
    {
        while (GbNode.TryRead(root, dictionary, out GbNode node))
        {
            root = minimum ? node.Left : node.Right;
            if (GbNode.IsEnd(root))
                return node;
        }

        throw clause.Clause(context, [root]);
    }
}
