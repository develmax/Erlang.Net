// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreeNames;

namespace Erlang;

internal static class GbIterator
{
    internal static Term Start(
        ProcessContext context,
        string operation,
        IReadOnlyList<Term> args,
        bool dictionary,
        GbIteratorFrames frames
    )
    {
        bool from = operation == IteratorFrom;
        Term? key = from ? args[0] : null;
        Term source = args[from ? 1 : 0];
        Term order = args.Count == (from ? 3 : 2) ? args[^1] : Term.A(Ordered);
        if (source is not TupleTerm { Items.Count: HeaderArity } tree || order is not Atom { Name: Ordered or Reversed })
            throw from ? frames.StartFrom.Clause(context, [key!, source, order]) : frames.Start.Clause(context, [source, order]);

        bool reverse = order is Atom { Name: Reversed };
        CollectionFrame caller = from
            ? reverse ? frames.BackwardFromCall : frames.ForwardFromCall
            : reverse ? frames.BackwardCall : frames.ForwardCall;
        CollectionFrame clause = from
            ? reverse ? frames.BackwardFrom : frames.ForwardFrom
            : reverse ? frames.Backward : frames.Forward;

        using var frame = caller.Enter(context);
        Term stack = GbRead.IteratorStack(
            context,
            tree.Items[1],
            Nil.Value,
            key,
            dictionary,
            reverse,
            clause
        );

        return Term.Tuple(order, stack);
    }

    internal static Term Advance(
        ProcessContext context,
        Term iterator,
        bool dictionary,
        GbIteratorFrames frames
    )
    {
        if (iterator is not TupleTerm { Items.Count: HeaderArity } state)
            throw frames.Next.Clause(context, [iterator]);
        if (state.Items[1] is Nil)
            return Term.A(NoResult);
        if (state.Items[0] is not Atom { Name: Ordered or Reversed } order || state.Items[1] is not Cons cell
            || !GbNode.TryRead(cell.Head, dictionary, out GbNode node))
            throw frames.Next.Clause(context, [iterator]);

        bool reverse = order.Name == Reversed;
        using var frame = (reverse ? frames.BackwardNext : frames.ForwardNext).Enter(context);
        Term stack = GbRead.IteratorStack(
            context,
            reverse ? node.Left : node.Right,
            cell.Tail,
            null,
            dictionary,
            reverse,
            reverse ? frames.Backward : frames.Forward
        );
        Term next = Term.Tuple(order, stack);

        return dictionary ? Term.Tuple(node.Key, node.Value!, next) : Term.Tuple(node.Key, next);
    }
}
