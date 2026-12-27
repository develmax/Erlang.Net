// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph_utils.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;
using E = Erlang.EtsFunctionNames;
using U = Erlang.DigraphUtilsNames;

namespace Erlang;

internal sealed partial class DigraphUtilsModule
{
    private ErlangException InvalidOptions(int arity)
        => Frame(U.Subgraph, arity, arity == 2 ? 307 : 340).Error(context, Term.A(ErlangErrorReasons.BadArgument));

    private async ValueTask<Term> Subgraph(
        Term graph,
        Term vertices,
        Term options,
        int arity
    )
    {
        Term type = Term.A(U.Inherit);
        bool keep = true;
        while (options is Cons cell)
        {
            await context.ReduceAsync();
            switch (cell.Head)
            {
                case TupleTerm { Items: [Atom { Name: U.Type }, var mode] }
                    when mode is Atom { Name: U.Inherit } or Cons or Nil:
                    type = mode;
                    break;
                case TupleTerm { Items: [Atom { Name: U.KeepLabels }, Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } value] }:
                    keep = value.Name == ErlangBooleanAtoms.True;
                    break;
                default:
                    throw InvalidOptions(arity);
            }
            options = cell.Tail;
        }
        if (options is not Nil)
            throw InvalidOptions(arity);

        Term? target;
        using (At(U.Subgraph, arity, arity == 2 ? 304 : 337))
        {
            type = await ResolveType(graph, type);
            try
            {
                target = await Graph(D.New, type);
            }
            catch (ErlangException error) when (error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
            {
                target = null;
            }
            if (target is not null)
            {
                await CopyVertices(
                    graph,
                    vertices,
                    target,
                    keep
                );
                await CopyEdges(graph, target, keep);
            }
        }
        if (target is null)
            throw InvalidOptions(arity);

        return target;
    }

    private async ValueTask<Term> ResolveType(Term graph, Term type)
    {
        if (type is Atom { Name: U.Inherit })
        {
            Term info;
            using (At(U.SubgraphOptions, 5, 507))
                info = await Graph(D.Info, graph);
            var cyclicity = (TupleTerm)await Lists(
                ListModuleNames.KeySearch,
                Term.A(D.Cyclicity),
                Term.I(1),
                info
            );
            var access = (TupleTerm)await Lists(
                ListModuleNames.KeySearch,
                Term.A(EtsInfoNames.Protection),
                Term.I(1),
                info
            );
            type = Term.List(((TupleTerm)cyclicity.Items[1]).Items[1], ((TupleTerm)access.Items[1]).Items[1]);
        }

        return type;
    }

    private async ValueTask CopyVertices(
        Term graph,
        Term vertices,
        Term target,
        bool keep
    )
    {
        using var frame = At(U.Subgraph, 4, 519);
        while (vertices is Cons cell)
        {
            await context.ReduceAsync();
            if (await Graph(D.Vertex, graph, cell.Head) is TupleTerm vertex)
            {
                if (keep)
                    await Graph(
                        D.AddVertex,
                        target,
                        cell.Head,
                        vertex.Items[1]
                    );
                else
                    await Graph(D.AddVertex, target, cell.Head);
            }
            vertices = cell.Tail;
        }
        if (vertices is not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
    }

    private async ValueTask CopyEdges(Term graph, Term target, bool keep)
    {
        using var frame = At(U.Subgraph, 4, 525);
        foreach (Term vertex in Cons.Items(await Graph(D.Vertices, target)))
        {
            foreach (Term id in Cons.Items(await Graph(D.OutEdges, graph, vertex)))
            {
                await context.ReduceAsync();
                var edge = (TupleTerm)await Graph(D.Edge, graph, id);
                if (await Graph(D.Vertex, target, edge.Items[2]) is TupleTerm)
                    await Graph(
                        D.AddEdge,
                        target,
                        id,
                        edge.Items[1],
                        edge.Items[2],
                        keep ? edge.Items[3] : Nil.Value
                    );
            }
        }
    }

    private async ValueTask<Term> Condensation(Term graph)
    {
        Term components;
        using (At(U.Condensation, 1, 365))
            components = await StrongComponents(graph);
        Term vertexIds = await Ets(E.New, Term.A(U.Condensation), Nil.Value);
        Term byId = await Ets(E.New, Term.A(U.Condensation), Nil.Value);
        int index = 0;
        foreach (Term component in Cons.Items(components))
        {
            Term id = Term.I(++index);
            foreach (Term vertex in Cons.Items(component))
            {
                await context.ReduceAsync();
                await Ets(E.Insert, vertexIds, Term.Tuple(vertex, id));
            }
            await Ets(E.Insert, byId, Term.Tuple(id, component));
        }

        Term result = await Graph(D.New, await ResolveType(graph, Term.A(U.Inherit)));
        foreach (Term component in Cons.Items(components))
            await Condense(
                graph,
                result,
                component,
                vertexIds,
                byId
            );
        await Ets(E.Delete, vertexIds);
        await Ets(E.Delete, byId);

        return result;
    }

    private async ValueTask Condense(
        Term graph,
        Term result,
        Term component,
        Term vertexIds,
        Term byId
    )
    {
        // Iterating the temporary set through ETS gives the selected backend's
        // neighbour order and therefore its generated edge IDs.
        Term adjacent = await Ets(E.New, Term.A(U.Condense), Nil.Value);
        foreach (Term vertex in Cons.Items(component))
        {
            foreach (Term neighbour in Cons.Items(await Graph(D.OutNeighbours, graph, vertex)))
            {
                await context.ReduceAsync();
                Term id = await LookupId(vertexIds, neighbour, 550);
                await Ets(E.Insert, adjacent, Term.Tuple(id));
            }
        }
        await Graph(D.AddVertex, result, component);
        Term next = await Ets(E.First, adjacent);
        while (next is not Atom { Name: EtsCursorNames.End })
        {
            await context.ReduceAsync();
            Term other = await LookupId(byId, next, 562);
            await Graph(D.AddVertex, result, other);
            if (!other.Equals(component))
                await Graph(
                    D.AddEdge,
                    result,
                    component,
                    other
                );
            next = await Ets(E.Next, adjacent, next);
        }
        await Ets(E.Delete, adjacent);
    }

    private async ValueTask<Term> LookupId(Term table, Term key, int line)
    {
        var entries = await Ets(E.Lookup, table, key);
        if (entries is not Cons { Head: TupleTerm { Items: [_, var id] }, Tail: Nil })
            throw Frame(U.Condense, 6, line).Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), entries));

        return id;
    }
}
