using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.CompilerOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static partial class CompilerOtpChecks
{
    private static ValueTask<Term> Graph(ProcessContext context, string function, params Term[] arguments)
        => Call(
            context,
            M.Name_graph,
            function,
            arguments
        );

    private static async Task<Term> Start(ProcessContext context, bool acyclic = false)
    {
        Term graph = acyclic
            ? await Graph(context, GraphNew, List(A(GraphAcyclic)))
            : await Graph(context, GraphNew);
        foreach (int vertex in new[] { 1, 2, 3 })
            graph = await Graph(
                context,
                GraphAddVertex,
                graph,
                I(vertex)
            );
        graph = await Graph(
            context,
            GraphAddEdge,
            graph,
            I(1),
            I(2)
        );

        return await Graph(
            context,
            GraphAddEdge,
            graph,
            I(2),
            I(3)
        );
    }

    private static async Task VerifyPersistence(ProcessContext context)
    {
        var original = await Start(context);
        var removed = await Graph(
            context,
            GraphDelVertex,
            original,
            I(2)
        );
        Require((await Graph(context, GraphNoEdges, original)).Equals(I(2)));
        Require((await Graph(context, GraphNoEdges, removed)).Equals(I(0)));
        Require((await Graph(context, GraphNoVertices, removed)).Equals(I(2)));
    }

    private static async Task VerifyAcyclic(ProcessContext context)
    {
        var graph = await Start(context, true);

        async Task Reject(int from, int to, Term expected)
        {
            try
            {
                await Graph(
                    context,
                    GraphAddEdge,
                    graph,
                    I(from),
                    I(to)
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(expected));
                Require(error.StackTraceTerm is Cons);
            }
        }

        await Reject(3, 1, Tuple(A(GraphBadEdge), Tuple(I(3), I(1))));
        await Reject(2, 2, Tuple(A(GraphBadEdge), Tuple(I(2), I(2))));
        await Reject(1, 4, Tuple(A(GraphBadVertex), I(4)));
        Require((await Graph(context, GraphNoEdges, graph)).Equals(I(2)));
    }

    private static async Task VerifyConnectivity(ProcessContext context)
    {
        var graph = await Start(context);
        var cycle = await Graph(
            context,
            GraphAddEdge,
            graph,
            I(3),
            I(1)
        );
        var components = await Graph(context, GraphStrong, cycle);
        Require(components is Cons { Tail: Nil } entry && Cons.Items(entry.Head).Count() == 3);
        var condensed = await Graph(context, GraphCondense, cycle);
        Require((await Graph(context, GraphNoVertices, condensed)).Equals(I(1)));
        Require((await Graph(context, GraphNoEdges, condensed)).Equals(I(0)));
    }

    private static async Task VerifyShortestPath(ProcessContext context)
    {
        var graph = await Start(context);
        Require((await Graph(
            context,
            GraphGetShort,
            graph,
            I(1),
            I(3)
        )).Equals(List(I(1), I(2), I(3))));
        Require((await Graph(
            context,
            GraphHasPath,
            graph,
            I(3),
            I(1)
        )).Equals(A(ErlangBooleanAtoms.False)));
        var shortcut = await Graph(
            context,
            GraphAddEdge,
            graph,
            I(1),
            I(3)
        );
        Require((await Graph(
            context,
            GraphGetShort,
            shortcut,
            I(1),
            I(3)
        )).Equals(List(I(1), I(3))));
    }

    private static async Task VerifyNumericKeys(ProcessContext context)
    {
        var graph = await Graph(context, GraphNew);
        var number = new FloatTerm(1.0);
        var first = await Graph(
            context,
            GraphAddVertex,
            graph,
            I(1),
            I(2)
        );
        var both = await Graph(
            context,
            GraphAddVertex,
            first,
            number,
            I(3)
        );
        Require((await Graph(context, GraphNoVertices, both)).Equals(I(2)));
        Require((await Graph(
            context,
            GraphVertex,
            both,
            I(1)
        )).Equals(I(2)));
        Require((await Graph(
            context,
            GraphVertex,
            both,
            number
        )).Equals(I(3)));
    }

    private static async Task VerifyFold(ProcessContext context)
    {
        var graph = await Graph(context, GraphNew);
        var pairs = new List<KeyValuePair<Term, Term>>();
        for (int i = 0; i < VertexCount; i++)
        {
            graph = await Graph(
                context,
                GraphAddVertex,
                graph,
                I(i),
                I(i + 1)
            );
            pairs.Add(new(I(i), I(i + 1)));
        }
        var identity = new ExternalFunctionIdentity(A(GraphMaps), A(GraphPut), FoldArity);
        var callback = context.Runtime.Functions.External(context.Runtime, identity);
        var result = await Graph(
            context,
            GraphFoldVertices,
            graph,
            callback,
            new MapTerm([])
        );
        Require(result.Equals(new MapTerm(pairs)));
    }
}
