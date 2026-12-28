// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;

namespace Erlang;

internal sealed partial class DigraphModule
{
    private async ValueTask<Term> Path(
        Term graph,
        Term from,
        Term to,
        bool cycle
    )
    {
        Term candidates;
        using (cycle ? At(D.Cycle, 2, 746) : At(D.Path, 3, 777))
            candidates = await Neighbours(graph, from, false);

        // one_path/8 restores the path on backtracking but keeps the complete
        // visited list. Its stack depth also distinguishes a loop from a cycle.
        var pending = new Stack<(Term Remaining, Term Path)>();
        Term path = Term.List(from);
        Term visited = path;
        while (true)
        {
            await context.ReduceAsync();
            if (candidates is not Cons cell)
            {
                if (!pending.TryPop(out var next))
                    break;
                (candidates, path) = next;
                continue;
            }
            Term vertex = cell.Head;
            candidates = cell.Tail;
            if (vertex.Equals(to))
            {
                if (!cycle || pending.Count != 0)
                    return await Lists(ListModuleNames.Reverse, new Cons(vertex, path));
                continue;
            }
            if (await Lists(ListModuleNames.Member, vertex, visited) is Atom { Name: ErlangBooleanAtoms.True })
                continue;

            pending.Push((candidates, path));
            using (At(D.FindPath, 8, 797))
                candidates = await Neighbours(graph, vertex, false);
            visited = new Cons(vertex, visited);
            path = new Cons(vertex, path);
        }
        if (cycle)
        {
            using var frame = At(D.Cycle, 2, 748);
            Term neighbours = await Neighbours(graph, from, false);
            if (await Lists(ListModuleNames.Member, from, neighbours) is Atom { Name: ErlangBooleanAtoms.True })
                return Term.List(from);
        }

        return CoreModules.Boolean(false);
    }

    private ValueTask<Term> Queue(string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            QueueModuleNames.Module,
            function,
            arguments
        );

    private async ValueTask<Term> ShortPath(Term graph, Term from, Term to)
    {
        // OTP builds an actual temporary predecessor graph. Its ETS allocation,
        // ownership and deletion are observable by other processes.
        Term tree = await New(Nil.Value);
        await InsertVertex(tree, from, Nil.Value);
        Term queue = await Queue(QueueModuleNames.New);
        using (At(D.ShortPath, 3, 849))
            queue = await Enqueue(graph, from, queue);
        Term path;
        using (At(D.ShortPath, 3, 850))
            path = await Search(
                graph,
                to,
                tree,
                queue
            );
        await Delete(tree);

        return path;
    }

    private async ValueTask<Term> Enqueue(Term graph, Term from, Term queue)
    {
        Term edges;
        using (At(D.QueueNeighbours, 3, 886))
            edges = await EdgeIds(graph, from, false);
        foreach (Term edge in Cons.Items(edges))
        {
            await context.ReduceAsync();
            queue = await Queue(QueueModuleNames.In, edge, queue);
        }

        return queue;
    }

    private async ValueTask<Term> Search(
        Term graph,
        Term sink,
        Term tree,
        Term queue
    )
    {
        while (true)
        {
            await context.ReduceAsync();
            Term next = await Queue(QueueModuleNames.Out, queue);
            if (next is TupleTerm { Items: [Atom { Name: QueueModuleNames.Empty }, _] })
                return CoreModules.Boolean(false);
            if (next is not TupleTerm { Items: [TupleTerm { Items: [Atom { Name: QueueModuleNames.Value }, var id] }, var rest] })
                throw Frame(D.Shortest, 4, 855).Case(context, next);
            queue = rest;
            Term edge;
            using (At(D.Shortest, 4, 857))
                edge = await Lookup(graph, id, false);
            if (edge is not TupleTerm { Items: [_, var from, var to, _] })
                throw Frame(D.Shortest, 4, 857).Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), edge));
            if (to.Equals(sink))
                return await Follow(tree, from, Term.List(to));
            if (await Lookup(tree, to, true) is not Atom { Name: ErlangBooleanAtoms.False })
                continue;

            await InsertVertex(tree, to, Nil.Value);
            await AddCheckedEdge(
                tree,
                await NextId(tree, false),
                to,
                from,
                Nil.Value
            );
            queue = await Enqueue(graph, to, queue);
        }
    }

    private async ValueTask<Term> Follow(Term tree, Term vertex, Term path)
    {
        while (true)
        {
            await context.ReduceAsync();
            path = new Cons(vertex, path);
            if (await Neighbours(tree, vertex, false) is not Cons next)
                return path;
            vertex = next.Head;
        }
    }
}
