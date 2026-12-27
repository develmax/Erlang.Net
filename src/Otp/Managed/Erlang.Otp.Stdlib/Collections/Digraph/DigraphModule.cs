// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph.erl. See licenses/OTP-LICENSE.txt.
using D = Erlang.DigraphNames;
using E = Erlang.EtsFunctionNames;

namespace Erlang;

internal sealed partial class DigraphModule(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] functions)
            {
                foreach (string function in functions)
                    target.RegisterReviewedManagedLibrary789(
                        DigraphLibraryNames.Graph,
                        function,
                        arity,
                        (caller, args) => new DigraphModule(caller).Invoke(function, args)
                    );
            }

            Add(0, D.New);
            Add(
                1,
                D.New,
                D.Delete,
                D.Info,
                D.AddVertex,
                D.VertexCount,
                D.Vertices,
                D.Sources,
                D.Sinks,
                D.EdgeCount,
                D.Edges
            );
            Add(
                2,
                D.AddVertex,
                D.Vertex,
                D.DeleteVertex,
                D.DeleteVertices,
                D.DeleteEdge,
                D.DeleteEdges,
                D.Edge,
                D.Edges
            );
            Add(
                2,
                D.InDegree,
                D.OutDegree,
                D.InNeighbours,
                D.OutNeighbours,
                D.InEdges,
                D.OutEdges,
                D.Cycle,
                D.ShortCycle
            );
            Add(
                3,
                D.AddVertex,
                D.AddEdge,
                D.DeletePath,
                D.Path,
                D.ShortPath
            );
            Add(4, D.AddEdge);
            Add(5, D.AddEdge);
        });

    private static CollectionFrame Frame(string function, int arity, int line)
        => DigraphSource.Frame(
            DigraphLibraryNames.Graph,
            function,
            arity,
            line
        );

    private IDisposable At(string function, int arity, int line) => Frame(function, arity, line).Enter(context);

    private ValueTask<Term> Ets(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            EtsModule.Name,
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

    private static bool IsGraph(Term value)
        => value is TupleTerm { Items: [Atom { Name: DigraphLibraryNames.Graph }, _, _, _, _] };

    private TupleTerm Graph(
        Term value,
        string function,
        int arity,
        int line
    )
    {
        if (!IsGraph(value))
            throw Frame(function, arity, line).Error(context,
                Term.Tuple(Term.A(NativeRecordNames.BadRecord), value));

        return (TupleTerm)value;
    }

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var caller = context.EnterSourceTailCall(DigraphLibraryNames.Graph, function);

        return await Dispatch(function, args);
    }

    private ValueTask<Term> Dispatch(string function, IReadOnlyList<Term> args)
    {
        if (function == D.New)
            return New(args.Count == 0 ? Nil.Value : args[0]);
        Term graph = args[0];
        Term key = args.Count == 1 ? Nil.Value : args[1];

        return function switch
        {
            D.Delete => Delete(graph),
            D.Info => Info(graph),
            D.AddVertex => AddVertex(graph, args),
            D.DeleteVertex => DeleteVertex(graph, key),
            D.DeleteVertices => DeleteVertices(graph, key),
            D.Vertex => Lookup(graph, key, true),
            D.VertexCount => Count(graph, true),
            D.Vertices => Select(graph, true),
            D.Sources or D.Sinks => CollectVertices(graph, function == D.Sources),
            D.AddEdge => AddEdge(graph, args),
            D.DeleteEdge => DeleteEdges(graph, Term.List(key)),
            D.DeleteEdges => DeleteEdges(graph, key),
            D.Edge => Lookup(graph, key, false),
            D.EdgeCount => Count(graph, false),
            D.Edges when args.Count == 1 => Select(graph, false),
            D.Edges => Incident(graph, key),
            D.InDegree or D.OutDegree => Degree(graph, key, function == D.InDegree),
            D.InEdges or D.OutEdges => EdgeIds(graph, key, function == D.InEdges),
            D.InNeighbours or D.OutNeighbours => Neighbours(graph, key, function == D.InNeighbours),
            D.DeletePath => DeletePath(graph, key, args[2]),
            D.Path => Path(
                graph,
                key,
                args[2],
                false
            ),
            D.Cycle => Path(
                graph,
                key,
                key,
                true
            ),
            D.ShortPath => ShortPath(graph, key, args[2]),
            D.ShortCycle => ShortPath(graph, key, key),
            _ => throw new ArgumentOutOfRangeException(nameof(function))
        };
    }

    private async ValueTask<Term> New(Term options)
    {
        string access = RuntimeEtsCoreNames.Protected;
        bool? cyclic = null;
        while (options is Cons cell)
        {
            await context.ReduceAsync();
            switch (cell.Head)
            {
                case Atom { Name: D.Cyclic or D.Acyclic } type:
                    // check_type accumulates in reverse order and set_type walks
                    // that list. The first cyclicity and last protection win.
                    cyclic ??= type.Name == D.Cyclic;
                    break;
                case Atom { Name: RuntimeEtsCoreNames.Private or RuntimeEtsCoreNames.Protected } protection:
                    access = protection.Name;
                    break;
                default:
                    throw Frame(D.New, 1, 173).Error(context, Term.A(ErlangErrorReasons.BadArgument));
            }
            options = cell.Tail;
        }
        if (options is not Nil)
            throw Frame(D.New, 1, 173).Error(context, Term.A(ErlangErrorReasons.BadArgument));

        Term vertices, edges, neighbours;
        var set = Term.List(Term.A(RuntimeEtsCoreNames.Set), Term.A(access));
        using (At(D.New, 1, 167))
            vertices = await Ets(E.New, Term.A(D.Vertices), set);
        using (At(D.New, 1, 168))
            edges = await Ets(E.New, Term.A(D.Edges), set);
        using (At(D.New, 1, 169))
            neighbours = await Ets(E.New, Term.A(D.Neighbours), Term.List(Term.A(RuntimeEtsCoreNames.Bag), Term.A(access)));
        using (At(D.New, 1, 170))
            await Ets(
                E.Insert,
                neighbours,
                Term.List(
                Term.Tuple(Term.A(D.VertexCounter), Term.I(0)),
                Term.Tuple(Term.A(D.EdgeCounter), Term.I(0)))
            );

        return Term.Tuple(
            Term.A(DigraphLibraryNames.Graph),
            vertices,
            edges,
            neighbours,
            CoreModules.Boolean(cyclic ?? true)
        );
    }

    private async ValueTask<Term> Delete(Term graph)
    {
        var fields = Graph(
            graph,
            D.Delete,
            1,
            214
        ).Items;
        using (At(D.Delete, 1, 214))
            await Ets(E.Delete, fields[D.VertexTable]);
        using (At(D.Delete, 1, 215))
            await Ets(E.Delete, fields[D.EdgeTable]);
        using (At(D.Delete, 1, 216))
            return await Ets(E.Delete, fields[D.NeighbourTable]);
    }

    private async ValueTask<Term> Info(Term graph)
    {
        var fields = Graph(
            graph,
            D.Info,
            1,
            236
        ).Items;
        string cyclicity = fields[D.CyclicField] switch
        {
            Atom { Name: ErlangBooleanAtoms.True } => D.Cyclic,
            Atom { Name: ErlangBooleanAtoms.False } => D.Acyclic,
            var value => throw Frame(D.Info, 1, 239).Case(context, value)
        };
        Term access;
        using (At(D.Info, 1, 243))
            access = await Ets(E.Info, fields[D.VertexTable], Term.A(EtsInfoNames.Protection));
        using var frame = At(D.Info, 1, 244);
        var memory = Term.A(EtsInfoNames.Memory);
        Term vertices = await Ets(E.Info, fields[D.VertexTable], memory);
        Term edges = await Ets(E.Info, fields[D.EdgeTable], memory);
        Term words = Add(vertices, edges);
        Term neighbours = await Ets(E.Info, fields[D.NeighbourTable], memory);

        return Term.List(
            Term.Tuple(Term.A(D.Cyclicity), Term.A(cyclicity)),
            Term.Tuple(memory, Add(words, neighbours)),
            Term.Tuple(Term.A(EtsInfoNames.Protection), access)
        );
    }

    private Term Add(Term left, Term right)
        => DigraphSource.Arithmetic(
            context,
            ErlangOperators.Plus,
            left,
            right
        );

    private async ValueTask<Term> NextId(Term graph, bool vertex)
    {
        string name = vertex ? D.NewVertexId : D.NewEdgeId;
        int line = vertex ? 545 : 531;
        var table = Graph(
            graph,
            name,
            1,
            line
        ).Items[D.NeighbourTable];
        var counter = Term.A(vertex ? D.VertexCounter : D.EdgeCounter);
        Term result;
        using (At(name, 1, line + 1))
            result = await Ets(E.Lookup, table, counter);
        if (result is not Cons { Head: TupleTerm { Items.Count: 2 } row, Tail: Nil }
            || !row.Items[0].Equals(counter))
            throw Frame(name, 1, line + 1).Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), result));
        Term value = row.Items[1];
        using (At(name, 1, line + 2))
            await Ets(E.Delete, table, counter);
        using (At(name, 1, line + 3))
            await Ets(E.Insert, table, Term.Tuple(counter, Add(value, Term.I(1))));

        return new Cons(Term.A(vertex ? D.VertexId : D.EdgeId), value);
    }
}
