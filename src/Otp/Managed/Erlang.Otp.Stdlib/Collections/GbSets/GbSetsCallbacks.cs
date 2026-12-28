// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_sets.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreeNames;
using static Erlang.GbSetsNames;
using static Erlang.GbSetsFrames;
using static Erlang.GbSetsModule;

namespace Erlang;

internal static class GbSetsCallbacks
{
    internal static async ValueTask<Term> Apply(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        Term source = args[^1];
        if (operation == Filter)
        {
            if (args[0] is not FunctionTerm { Arity: 1 } predicate)
                throw FilterClause.Clause(context, args);

            return await Select(context, predicate, source);
        }
        if (source is not TupleTerm { Items.Count: HeaderArity } tree || args[0] is not FunctionTerm callback
            || callback.Arity != (operation == Fold ? 2 : 1))
        {
            var frame = operation == Fold ? FoldClause : operation == Map ? MapClause : FilterMapClause;

            throw frame.Clause(context, args);
        }

        if (operation == Fold)
            return await FoldTree(
                context,
                callback,
                args[1],
                tree.Items[1]
            );

        Term list;
        using ((operation == Map ? MapCall : FilterMapCall).Enter(context))
            list = await Transform(
                context,
                callback,
                tree.Items[1],
                operation == FilterMap
            );

        return await FromElements(context, list);
    }

    private static async ValueTask<Term> Select(ProcessContext context, FunctionTerm callback, Term source)
    {
        using var caller = FilterCall.Enter(context);
        if (source is not TupleTerm { Items.Count: HeaderArity } tree)
            throw ListClause.Clause(context, [source]);

        var selected = new List<Term>();
        foreach (Term item in Cons.Items(await Elements(context, tree.Items[1])))
        {
            await context.ReduceAsync();
            using var kept = selected.Count > 0 ? FilterPending.Enter(context) : null;
            Term result = await FilterPredicate.Invoke(context, callback, [item]);
            if (result is Atom { Name: ErlangBooleanAtoms.True })
                selected.Add(item);
            else if (result is not Atom { Name: ErlangBooleanAtoms.False })
                throw FilterPredicate.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadFilter), result));
        }

        return OrderedSet(Cons.From(selected));
    }

    private static async ValueTask<Term> FoldTree(
        ProcessContext context,
        FunctionTerm callback,
        Term acc,
        Term root
    )
    {
        var path = new Stack<GbNode>();
        while (true)
        {
            while (GbNode.TryRead(root, false, out GbNode node))
            {
                path.Push(node);
                root = node.Left;
            }
            // fold_1/3 has a catch-all base case for non-nodes.
            if (!path.TryPop(out GbNode current))
                return acc;

            await context.ReduceAsync();
            using var parent = path.Count == 0 ? null : FoldLeft.Enter(context);
            acc = await FoldCallback.Invoke(context, callback, [current.Key, acc]);
            root = current.Right;
        }
    }

    // map_1 and filtermap_1 evaluate the callback before the right subtree.
    // The transformed element is prepended when returning from that subtree.
    // The subsequent call on the left is a tail call.
    private static async ValueTask<Term> Transform(
        ProcessContext context,
        FunctionTerm callback,
        Term root,
        bool filter
    )
    {
        var path = new Stack<(Term Left, Term? Item, IDisposable Scope)>();
        Term list = Nil.Value;
        try
        {
            while (true)
            {
                while (GbNode.TryRead(root, false, out GbNode node))
                {
                    await context.ReduceAsync();
                    var frame = filter ? FilterMapCallback : MapCallback;
                    Term result = await frame.Invoke(context, callback, [node.Key]);
                    var (item, right) = filter ? Choose(context, node.Key, result) : (result, MapRight);
                    path.Push((node.Left, item, right.Enter(context)));
                    root = node.Right;
                }
                if (!GbNode.IsEnd(root))
                    throw (filter ? FilterMapNode : MapNode).Clause(context, [root, callback, list]);
                if (!path.TryPop(out var pending))
                    return list;
                pending.Scope.Dispose();
                if (pending.Item is not null)
                    list = new Cons(pending.Item, list);
                root = pending.Left;
            }
        }
        finally
        {
            while (path.TryPop(out var pending))
                pending.Scope.Dispose();
        }
    }

    private static (Term? Item, CollectionFrame Right) Choose(ProcessContext context, Term item, Term result)
        => result switch
        {
            Atom { Name: ErlangBooleanAtoms.True } => (item, FilterMapKeep),
            Atom { Name: ErlangBooleanAtoms.False } => (null, FilterMapDrop),
            TupleTerm { Items.Count: 2 } pair when pair.Items[0] is Atom { Name: ErlangBooleanAtoms.True }
                => (pair.Items[1], FilterMapReplace),
            _ => throw FilterMapCallback.Case(context, result)
        };
}
