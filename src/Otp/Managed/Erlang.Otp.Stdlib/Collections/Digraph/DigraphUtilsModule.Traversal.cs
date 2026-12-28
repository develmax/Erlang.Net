// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph_utils.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;
using U = Erlang.DigraphUtilsNames;

namespace Erlang;

internal sealed partial class DigraphUtilsModule
{
    private enum Direction
    {
        In,
        Out,
        Both
    }

    private async ValueTask<Term> Components(Term graph)
    {
        Term vertices;
        using (At(U.Forest, 2, 426))
            vertices = await Graph(D.Vertices, graph);

        return await Forest(graph, vertices, Direction.Both);
    }

    private async ValueTask<Term> StrongComponents(Term graph)
    {
        Term order;
        using (At(U.StrongComponents, 1, 136))
            order = await ReversePostorder(graph);

        return await Forest(graph, order, Direction.In);
    }

    private async ValueTask<Term> CyclicComponents(Term graph)
    {
        Term components;
        using (At(U.CyclicComponents, 1, 151))
            components = await StrongComponents(graph);
        Term retained = Nil.Value;
        foreach (Term component in Cons.Items(components))
        {
            await context.ReduceAsync();
            if (component is not Cons { Tail: Nil } single || await Reflexive(graph, single.Head))
                retained = new Cons(component, retained);
        }

        return retained;
    }

    private async ValueTask<Term> Reach(string function, IReadOnlyList<Term> args)
    {
        int line = function switch
        {
            U.Reachable => 164,
            U.ReachableNeighbours => 179,
            U.Reaching => 193,
            _ => 207
        };
        if (args[0] is not (Nil or Cons))
            throw Frame(function, 2, line).Clause(context, args);
        Direction direction = function is U.Reachable or U.ReachableNeighbours ? Direction.Out : Direction.In;
        bool includeRoots = function is U.Reachable or U.Reaching;
        Term trees;
        using (At(function, 2, line + 1))
            trees = await Forest(
                args[1],
                args[0],
                direction,
                includeRoots
            );

        return await Lists(ListModuleNames.Append, trees);
    }

    private async ValueTask<Term> TopSort(Term graph)
    {
        Term order;
        using (At(U.TopSort, 1, 221))
            order = await ReversePostorder(graph);
        using var frame = At(U.TopSort, 1, 222);
        Term forest = await Forest(graph, order, Direction.In);
        Term vertices = await Graph(D.Vertices, graph);

        return Cons.Items(forest).Count() == Cons.Items(vertices).Count() ? order : CoreModules.Boolean(false);
    }

    private async ValueTask<Term> Roots(Term graph)
    {
        var roots = new List<Term>();
        using (At(U.Roots, 1, 421))
        {
            foreach (Term vertex in Cons.Items(await Graph(D.Vertices, graph)))
            {
                await context.ReduceAsync();
                if ((await Graph(D.InDegree, graph, vertex)).Equals(Term.I(0)))
                    roots.Add(vertex);
            }
        }
        using (At(U.Roots, 1, 422))
        {
            foreach (Cons component in Cons.Items(await CyclicComponents(graph)))
                roots.Add(component.Head);
        }

        return Cons.From(roots);
    }

    private async ValueTask<Term> Preorder(Term graph)
    {
        Term trees;
        using (At(U.Preorder, 1, 396))
            trees = await Forest(graph, await Roots(graph), Direction.Out);

        return await Lists(ListModuleNames.Reverse, await Lists(ListModuleNames.Append, trees));
    }

    private async ValueTask<Term> Postorder(Term graph)
    {
        Term reverse;
        using (At(U.Postorder, 1, 413))
            reverse = await PostTraverse(graph, await Roots(graph));

        return await Lists(ListModuleNames.Reverse, reverse);
    }

    private async ValueTask<Term> Neighbours(
        Term graph,
        Term vertex,
        Direction direction,
        Term rest
    )
    {
        // inout/3 calls out/3 first and prepends the incoming neighbours.
        if (direction != Direction.In)
            rest = Cons.From(Cons.Items(await Graph(D.OutNeighbours, graph, vertex)), rest);
        if (direction != Direction.Out)
            rest = Cons.From(Cons.Items(await Graph(D.InNeighbours, graph, vertex)), rest);

        return rest;
    }

    private async ValueTask<bool> Seen(Term vertex, Term visited)
        => await Sets(SetsNames.IsElement, vertex, visited) is Atom { Name: ErlangBooleanAtoms.True };

    private async ValueTask<Term> Forest(
        Term graph,
        Term roots,
        Direction direction,
        bool includeRoots = true
    )
    {
        Term visited = await Sets(SetsNames.New);
        Term trees = Nil.Value;
        using var frame = At(U.Forest, 4, 434);
        while (roots is Cons root)
        {
            roots = root.Tail;
            if (!includeRoots && await Seen(root.Head, visited))
                continue;
            Term pending = includeRoots ? Term.List(root.Head) : await Neighbours(
                graph,
                root.Head,
                direction,
                Nil.Value
            );
            Term tree = Nil.Value;
            while (pending is Cons cell)
            {
                await context.ReduceAsync();
                pending = cell.Tail;
                Term vertex = cell.Head;
                if (await Seen(vertex, visited))
                    continue;
                visited = await Sets(SetsNames.AddElement, vertex, visited);
                pending = await Neighbours(
                    graph,
                    vertex,
                    direction,
                    pending
                );
                tree = new Cons(vertex, tree);
            }
            if (tree is not Nil)
                trees = new Cons(tree, trees);
        }
        if (roots is not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return trees;
    }

    private async ValueTask<Term> ReversePostorder(Term graph)
    {
        using var frame = At(U.ReversePostorder, 1, 460);

        return await PostTraverse(graph, await Graph(D.Vertices, graph));
    }

    private async ValueTask<Term> PostTraverse(Term graph, Term pending)
    {
        var stack = new Stack<(Term Vertex, Term Remaining)>();
        Term visited = await Sets(SetsNames.New);
        Term result = Nil.Value;
        while (true)
        {
            await context.ReduceAsync();
            if (pending is Cons cell)
            {
                pending = cell.Tail;
                if (await Seen(cell.Head, visited))
                    continue;
                visited = await Sets(SetsNames.AddElement, cell.Head, visited);
                stack.Push((cell.Head, pending));
                pending = await Graph(D.OutNeighbours, graph, cell.Head);
                continue;
            }
            if (!stack.TryPop(out var current))
                return result;

            result = new Cons(current.Vertex, result);
            pending = current.Remaining;
        }
    }
}
