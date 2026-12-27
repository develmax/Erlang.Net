// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph_utils.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;
using U = Erlang.DigraphUtilsNames;

namespace Erlang;

internal sealed partial class DigraphUtilsModule(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] functions)
            {
                foreach (string function in functions)
                    target.RegisterReviewedManagedLibrary789(
                        DigraphLibraryNames.Utilities,
                        function,
                        arity,
                        (caller, args) => new DigraphUtilsModule(caller).Invoke(function, args)
                    );
            }

            Add(
                1,
                U.Components,
                U.StrongComponents,
                U.CyclicComponents,
                U.TopSort,
                U.IsAcyclic
            );
            Add(
                1,
                U.Root,
                U.IsArborescence,
                U.IsTree,
                U.LoopVertices,
                U.Condensation,
                U.Preorder,
                U.Postorder
            );
            Add(
                2,
                U.Reachable,
                U.ReachableNeighbours,
                U.Reaching,
                U.ReachingNeighbours,
                U.Subgraph
            );
            Add(3, U.Subgraph);
        });

    private static CollectionFrame Frame(string function, int arity, int line)
        => DigraphSource.Frame(
            DigraphLibraryNames.Utilities,
            function,
            arity,
            line
        );

    private IDisposable At(string function, int arity, int line) => Frame(function, arity, line).Enter(context);

    private ValueTask<Term> Graph(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            DigraphLibraryNames.Graph,
            name,
            arguments
        );

    private ValueTask<Term> Lists(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            name,
            arguments
        );

    private ValueTask<Term> Sets(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            SetsNames.Module,
            name,
            arguments
        );

    private ValueTask<Term> Ets(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            EtsModule.Name,
            name,
            arguments
        );

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var caller = context.EnterSourceTailCall(DigraphLibraryNames.Utilities, function);
        Term graph = args[0];
        switch (function)
        {
            case U.Components:
                return await Components(graph);
            case U.StrongComponents:
                return await StrongComponents(graph);
            case U.CyclicComponents:
                return await CyclicComponents(graph);
            case U.Reachable or U.ReachableNeighbours or U.Reaching or U.ReachingNeighbours:
                return await Reach(function, args);
            case U.TopSort:
                return await TopSort(graph);
            case U.IsAcyclic:
                using (At(U.IsAcyclic, 1, 235))
                    return CoreModules.Boolean(await LoopVertices(graph) is Nil
                        && await TopSort(graph) is not Atom { Name: ErlangBooleanAtoms.False });
            case U.Root:
                return await Root(graph);
            case U.IsArborescence:
                using (At(U.IsArborescence, 1, 272))
                    return CoreModules.Boolean(await Root(graph) is not Atom { Name: U.No });
            case U.IsTree:
                using (At(U.IsTree, 1, 282))
                    return CoreModules.Boolean(await HasTreeSize(graph) && await Components(graph) is Cons { Tail: Nil });
            case U.LoopVertices:
                return await LoopVertices(graph);
            case U.Preorder:
                return await Preorder(graph);
            case U.Postorder:
                return await Postorder(graph);
            case U.Subgraph:
                return await Subgraph(
                    graph,
                    args[1],
                    args.Count == 2 ? Nil.Value : args[2],
                    args.Count
                );
            case U.Condensation:
                return await Condensation(graph);
            default:
                throw new ArgumentOutOfRangeException(nameof(function));
        }
    }

    private async ValueTask<bool> HasTreeSize(Term graph)
    {
        var edges = await Graph(D.EdgeCount, graph);
        var vertices = await Graph(D.VertexCount, graph);

        return edges.Equals(DigraphSource.Arithmetic(
            context,
            ErlangOperators.Minus,
            vertices,
            Term.I(1)
        ));
    }

    private async ValueTask<Term> Root(Term graph)
    {
        using (At(U.Root, 1, 246))
        {
            if (!await HasTreeSize(graph))
                return Term.A(U.No);
        }
        Term? root = null;
        try
        {
            foreach (Term vertex in Cons.Items(await Graph(D.Vertices, graph)))
            {
                await context.ReduceAsync();
                var degree = await Graph(D.InDegree, graph, vertex);
                if (degree.Equals(Term.I(1)))
                    continue;
                if (root is not null || !degree.Equals(Term.I(0)))
                    return Term.A(U.No);
                root = vertex;
            }
        }
        catch (ErlangException)
        {
            return Term.A(U.No);
        }

        return root is null ? Term.A(U.No) : Term.Tuple(Term.A(U.Yes), root);
    }

    private async ValueTask<bool> Reflexive(Term graph, Term vertex)
    {
        Term outgoing = await Graph(D.OutNeighbours, graph, vertex);

        return await Lists(ListModuleNames.Member, vertex, outgoing) is Atom { Name: ErlangBooleanAtoms.True };
    }

    private async ValueTask<Term> LoopVertices(Term graph)
    {
        using var frame = At(U.LoopVertices, 1, 294);
        var result = new List<Term>();
        foreach (Term vertex in Cons.Items(await Graph(D.Vertices, graph)))
        {
            await context.ReduceAsync();
            if (await Reflexive(graph, vertex))
                result.Add(vertex);
        }

        return Cons.From(result);
    }
}
