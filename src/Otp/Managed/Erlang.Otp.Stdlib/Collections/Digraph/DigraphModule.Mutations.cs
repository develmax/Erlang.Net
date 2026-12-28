// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;
using E = Erlang.EtsFunctionNames;

namespace Erlang;

internal sealed partial class DigraphModule
{
    private async ValueTask<Term> AddVertex(Term graph, IReadOnlyList<Term> args)
    {
        Term vertex;
        if (args.Count == 1)
        {
            using var frame = At(D.AddVertex, 1, 256);
            vertex = await NextId(graph, true);
        }
        else
        {
            vertex = args[1];
        }

        return await InsertVertex(graph, vertex, args.Count == 3 ? args[2] : Nil.Value);
    }

    private async ValueTask<Term> InsertVertex(Term graph, Term vertex, Term label)
    {
        var table = Graph(
            graph,
            D.InsertVertex,
            2,
            565
        ).Items[D.VertexTable];
        using (At(D.InsertVertex, 2, 565))
            await Ets(E.Insert, table, Term.Tuple(vertex, label));

        return vertex;
    }

    private async ValueTask<Term> AddEdge(Term graph, IReadOnlyList<Term> args)
    {
        if (args.Count == 5)
            return await AddCheckedEdge(
                graph,
                args[1],
                args[2],
                args[3],
                args[4]
            );

        Term key;
        using (At(D.AddEdge, args.Count, args.Count == 3 ? 422 : 439))
            key = await NextId(graph, false);

        return await AddCheckedEdge(
            graph,
            key,
            args[1],
            args[2],
            args.Count == 3 ? Nil.Value : args[3]
        );
    }

    private static Term Error(string tag, Term detail)
        => Term.Tuple(Term.A(CommonAtomNames.Error), Term.Tuple(Term.A(tag), detail));

    private async ValueTask<Term> AddCheckedEdge(
        Term graph,
        Term edge,
        Term from,
        Term to,
        Term label
    )
    {
        var fields = Graph(
            graph,
            D.AddCheckedEdge,
            2,
            651
        ).Items;
        Term vertices = fields[D.VertexTable];
        using (At(D.AddCheckedEdge, 2, 651))
        {
            if (await Ets(E.Member, vertices, from) is Atom { Name: ErlangBooleanAtoms.False })
                return Error(D.BadVertex, from);
        }
        using (At(D.AddCheckedEdge, 2, 654))
        {
            if (await Ets(E.Member, vertices, to) is Atom { Name: ErlangBooleanAtoms.False })
                return Error(D.BadVertex, to);
        }
        using (At(D.AddCheckedEdge, 2, 657))
        using (At(D.OtherEdge, 4, 668))
        {
            var existing = await Ets(E.Lookup, fields[D.EdgeTable], edge);
            if (existing is Cons { Head: TupleTerm { Items: [_, var start, var end, _] }, Tail: Nil }
                && (!start.Equals(from) || !end.Equals(to)))
                return Error(D.BadEdge, Term.List(from, to));
        }

        if (fields[D.CyclicField] is Atom { Name: ErlangBooleanAtoms.False })
        {
            if (from.Equals(to))
                return Error(D.BadEdge, Term.List(from, to));
            using var frame = At(D.AddAcyclic, 5, 688);
            var path = await Path(
                graph,
                to,
                from,
                false
            );
            if (path is not Atom { Name: ErlangBooleanAtoms.False })
                return Error(D.BadEdge, path);
        }

        // The neighbour table is a bag. Replacing a label therefore preserves
        // both the edge ID and its original position in each adjacency list.
        using (At(D.InsertEdge, 5, 678))
            await Ets(
                E.Insert,
                fields[D.NeighbourTable],
                Term.List(
                Term.Tuple(Direction(false, from), edge),
                Term.Tuple(Direction(true, to), edge))
            );
        using (At(D.InsertEdge, 5, 679))
            await Ets(E.Insert, fields[D.EdgeTable], Term.Tuple(
                edge,
                from,
                to,
                label
            ));

        return edge;
    }

    private async ValueTask<Term> DeleteVertices(Term graph, Term vertices)
    {
        while (vertices is Cons cell)
        {
            await context.ReduceAsync();
            using (At(D.RemoveVertices, 2, 584))
                await DeleteVertex(graph, cell.Head);
            vertices = cell.Tail;
        }
        if (vertices is not Nil || !IsGraph(graph))
            throw Frame(D.RemoveVertices, 2, 583).Clause(context, [vertices, graph]);

        return CoreModules.Boolean(true);
    }

    private async ValueTask<Term> DeleteVertex(Term graph, Term vertex)
    {
        var fields = Graph(
            graph,
            D.RemoveVertex,
            2,
            589
        ).Items;
        using (At(D.RemoveVertex, 2, 589))
            await DeleteNeighbours(graph, await Ets(E.Lookup, fields[D.NeighbourTable], Direction(true, vertex)));
        using (At(D.RemoveVertex, 2, 590))
            await DeleteNeighbours(graph, await Ets(E.Lookup, fields[D.NeighbourTable], Direction(false, vertex)));
        using var frame = At(D.RemoveVertex, 2, 591);

        return await Ets(E.Delete, fields[D.VertexTable], vertex);
    }

    private async ValueTask DeleteNeighbours(Term graph, Term neighbours)
    {
        while (neighbours is Cons { Head: TupleTerm { Items: [_, var edge] } } cell)
        {
            await context.ReduceAsync();
            await DeleteOne(graph, edge, true);
            neighbours = cell.Tail;
        }
        if (neighbours is not Nil)
            throw Frame(D.RemoveNeighbours, 2, 593).Clause(context, [neighbours, graph]);
    }

    private async ValueTask<Term> DeleteEdges(Term graph, Term edges)
    {
        while (edges is Cons cell)
        {
            await context.ReduceAsync();
            await DeleteOne(graph, cell.Head, false);
            edges = cell.Tail;
        }
        if (edges is not Nil || !IsGraph(graph))
            throw Frame(D.RemoveEdges, 2, 606).Clause(context, [edges, graph]);

        return CoreModules.Boolean(true);
    }

    private async ValueTask DeleteOne(Term graph, Term edge, bool neighbour)
    {
        string function = neighbour ? D.RemoveNeighbours : D.RemoveEdges;
        int line = neighbour ? 594 : 607;
        var fields = Graph(
            graph,
            function,
            2,
            line
        ).Items;
        Term found;
        using (At(function, 2, line))
            found = await Ets(E.Lookup, fields[D.EdgeTable], edge);
        if (found is Nil)
            return;
        if (found is not Cons { Head: TupleTerm { Items: [var key, var from, var to, _] }, Tail: Nil }
            || !key.Equals(edge))
            throw Frame(function, 2, line).Case(context, found);
        using var frame = At(function, 2, neighbour ? 596 : 609);
        await RemoveEdge(
            (TupleTerm)graph,
            edge,
            from,
            to
        );
    }

    private async ValueTask RemoveEdge(
        TupleTerm graph,
        Term edge,
        Term from,
        Term to
    )
    {
        Term remove = Term.List(CoreModules.Boolean(true));
        Term pattern = Term.List(
            Term.Tuple(Term.Tuple(Direction(true, to), edge), Nil.Value, remove),
            Term.Tuple(Term.Tuple(Direction(false, from), edge), Nil.Value, remove)
        );
        using (At(D.RemoveEdge, 4, 617))
            await Ets(E.SelectDelete, graph.Items[D.NeighbourTable], pattern);
        using (At(D.RemoveEdge, 4, 619))
            await Ets(E.Delete, graph.Items[D.EdgeTable], edge);
    }

    private async ValueTask<Term> DeletePath(Term graph, Term from, Term to)
    {
        while (true)
        {
            await context.ReduceAsync();
            Term path;
            using (At(D.DeletePath, 3, 716))
                path = await Path(
                    graph,
                    from,
                    to,
                    false
                );
            if (path is Atom { Name: ErlangBooleanAtoms.False })
                return CoreModules.Boolean(true);
            while (path is Cons { Head: var start, Tail: Cons rest })
            {
                Term end = rest.Head;
                var ids = await EdgeIds(graph, start, false);
                foreach (Term id in Cons.Items(ids))
                {
                    Term found = await Lookup(graph, id, false);
                    if (found is TupleTerm { Items: [_, var source, var target, _] }
                        && source.Equals(start) && target.Equals(end))
                        await RemoveEdge(
                            (TupleTerm)graph,
                            id,
                            start,
                            end
                        );
                }
                path = rest;
            }
        }
    }
}
