// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;
using E = Erlang.EtsFunctionNames;

namespace Erlang;

internal sealed partial class DigraphModule
{
    private static readonly Term variable = Term.A(D.FirstVariable);
    private static readonly Term wildcard = Term.A(MatchSpecNames.Wildcard);
    private static readonly Term vertexKeys = Term.List(SelectKey(Term.Tuple(variable, wildcard)));
    private static readonly Term edgeKeys = Term.List(SelectKey(Term.Tuple(
        variable,
        wildcard,
        wildcard,
        wildcard
    )));

    private static Term SelectKey(Term pattern) => Term.Tuple(pattern, Nil.Value, Term.List(variable));

    private static Term Direction(bool incoming, Term vertex)
        => Term.Tuple(Term.A(incoming ? D.In : D.Out), vertex);

    private async ValueTask<Term> Lookup(Term graph, Term key, bool vertex)
    {
        string function = vertex ? D.Vertex : D.Edge;
        int line = vertex ? 307 : 518;
        var fields = Graph(
            graph,
            function,
            2,
            line
        ).Items;
        Term values;
        using (At(function, 2, line))
            values = await Ets(E.Lookup, fields[vertex ? D.VertexTable : D.EdgeTable], key);

        return values switch
        {
            Nil => CoreModules.Boolean(false),
            Cons { Tail: Nil } cell => cell.Head,
            _ => throw Frame(function, 2, line).Case(context, values)
        };
    }

    private ValueTask<Term> Count(Term graph, bool vertex)
    {
        var fields = Graph(
            graph,
            vertex ? D.VertexCount : D.EdgeCount,
            1,
            vertex ? 317 : 480
        ).Items;

        return Ets(E.Info, fields[vertex ? D.VertexTable : D.EdgeTable], Term.A(EtsInfoNames.Size));
    }

    private async ValueTask<Term> Select(Term graph, bool vertex)
    {
        string function = vertex ? D.Vertices : D.Edges;
        int line = vertex ? 325 : 488;
        var fields = Graph(
            graph,
            function,
            1,
            line
        ).Items;
        using var frame = At(function, 1, line);

        return await Ets(E.Select, fields[vertex ? D.VertexTable : D.EdgeTable], vertex ? vertexKeys : edgeKeys);
    }

    private async ValueTask<Term> CollectVertices(Term graph, bool source)
    {
        Term vertices;
        using (At(D.CollectVertices, 2, 572))
            vertices = await Select(graph, true);
        var table = ((TupleTerm)graph).Items[D.NeighbourTable];
        Term collected = Nil.Value;
        foreach (Term vertex in Cons.Items(vertices))
        {
            await context.ReduceAsync();
            if (await Ets(E.Member, table, Direction(source, vertex)) is Atom { Name: ErlangBooleanAtoms.False })
                collected = new Cons(vertex, collected);
        }

        return collected;
    }

    private async ValueTask<Term> Degree(Term graph, Term vertex, bool incoming)
    {
        string function = incoming ? D.InDegree : D.OutDegree;
        int line = incoming ? 353 : 387;
        var fields = Graph(
            graph,
            function,
            2,
            line
        ).Items;
        using var frame = At(function, 2, line);
        Term rows = await Ets(E.Lookup, fields[D.NeighbourTable], Direction(incoming, vertex));

        return Term.I(Cons.Items(rows).Count());
    }

    private async ValueTask<Term> EdgeIds(Term graph, Term vertex, bool incoming)
    {
        string function = incoming ? D.InEdges : D.OutEdges;
        int line = incoming ? 379 : 413;
        var fields = Graph(
            graph,
            function,
            2,
            line
        ).Items;
        using var frame = At(function, 2, line);
        Term rows = await Ets(E.Lookup, fields[D.NeighbourTable], Direction(incoming, vertex));
        var ids = new List<Term>();
        foreach (Term row in Cons.Items(rows))
        {
            if (row is TupleTerm { Items: [TupleTerm { Items.Count: 2 }, var id] })
                ids.Add(id);
        }

        return Cons.From(ids);
    }

    private async ValueTask<Term> Neighbours(Term graph, Term vertex, bool incoming)
    {
        string function = incoming ? D.InNeighbours : D.OutNeighbours;
        var fields = Graph(
            graph,
            function,
            2,
            incoming ? 365 : 399
        ).Items;
        Term rows;
        using (At(function, 2, incoming ? 367 : 401))
            rows = await Ets(E.Lookup, fields[D.NeighbourTable], Direction(incoming, vertex));
        Term table = fields[D.EdgeTable];
        var position = Term.I(incoming ? D.SourcePosition : D.TargetPosition);
        Term result = Nil.Value;
        while (rows is Cons { Head: TupleTerm { Items: [_, var edge] } } cell)
        {
            await context.ReduceAsync();
            using var frame = At(D.CollectElements, 4, 559);
            Term neighbour = await Ets(
                E.LookupElement,
                table,
                edge,
                position
            );
            result = new Cons(neighbour, result);
            rows = cell.Tail;
        }
        if (rows is not Nil)
            throw Frame(D.CollectElements, 4, 557).Clause(context, [rows, table, position, result]);

        return result;
    }

    private async ValueTask<Term> Incident(Term graph, Term vertex)
    {
        var fields = Graph(
            graph,
            D.Edges,
            2,
            501
        ).Items;
        using var frame = At(D.Edges, 2, 501);

        return await Ets(
            E.Select,
            fields[D.NeighbourTable],
            Term.List(
            SelectKey(Term.Tuple(Direction(false, vertex), variable)),
            SelectKey(Term.Tuple(Direction(true, vertex), variable)))
        );
    }
}
