using Erlang;
using static SofsCheckNames;

internal sealed class SofsCheckInputs(ProcessContext context)
{
    internal readonly List<Term> Events = [];
    private readonly List<Term> graphs = [];
    private Term? tables;

    private ValueTask<Term> Call(string module, string operation, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            operation,
            args
        );

    private static Term Sort(Term list) => Cons.From(Cons.Items(list).OrderBy(static term => term));

    internal async ValueTask<Term[]> Arguments(string function, Term args)
    {
        if (function is ToGraph or FromGraph)
            tables = Sort(await Call(Ets, All));

        List<Term> result = [];
        foreach (Term value in Cons.Items(args))
        {
            if (value is TupleTerm { Items: [Atom { Name: Graph }, var vertices, var edges] })
            {
                Term graph = await Call(Digraph, New);
                graphs.Add(graph);
                foreach (Term vertex in Cons.Items(vertices))
                    await Call(
                        Digraph,
                        AddVertex,
                        graph,
                        vertex
                    );
                foreach (TupleTerm edge in Cons.Items(edges))
                    await Call(
                        Digraph,
                        AddEdge,
                        graph,
                        edge.Items[0],
                        edge.Items[1]
                    );
                result.Add(graph);
            }
            else
                result.Add(Callback(value));
        }

        return result.ToArray();
    }

    internal async ValueTask<Term> GraphView(Term graph)
    {
        graphs.Add(graph);
        var rows = new List<Term>();
        foreach (Term vertex in Cons.Items(Sort(await Call(Digraph, Vertices, graph))))
            rows.Add(Term.Tuple(vertex, Sort(await Call(
                Digraph,
                OutNeighbours,
                graph,
                vertex
            ))));

        var edges = new List<Term>();
        foreach (Term edge in Cons.Items(await Call(Digraph, Edges, graph)))
            edges.Add(await Call(
                Digraph,
                Edge,
                graph,
                edge
            ));
        var info = Cons.Items(await Call(Digraph, Info, graph)).Where(static item =>
            item is not TupleTerm { Items: [Atom { Name: Memory }, _] });

        return Term.Tuple(Cons.From(rows), Cons.From(edges.OrderBy(static value => value)), Cons.From(info.OrderBy(static value => value)));
    }

    internal async ValueTask Clean()
    {
        foreach (Term graph in graphs)
        {
            if (await Call(Digraph, Delete, graph) is not Atom { Name: True })
                throw new InvalidDataException(TableLeak);
        }
        if (tables is not null && !tables.Equals(Sort(await Call(Ets, All))))
            throw new InvalidDataException(TableLeak);
    }

    private Term Callback(Term term)
    {
        if (term is TupleTerm { Items: [Atom { Name: External }, var inner] })
            return Term.Tuple(Term.A(External), Callback(inner));
        if (term is not TupleTerm { Items: [Atom { Name: Event }, Atom op] })
            return term;
        if (op.Name == Binary)
            return new FunctionTerm(2, static (_, args) => ValueTask.FromResult<Term>(Term.Tuple(args[0], args[1])));

        return new FunctionTerm(1, (_, args) => Respond(op.Name, args[0]));
    }

    private async ValueTask<Term> Respond(string op, Term value)
    {
        Events.Add(value);
        switch (op)
        {
            case Keep:
                return Term.A(True);
            case Drop:
                return Term.A(False);
            case Invalid:
                return Term.A(Unexpected);
            case Fail:
                throw new ErlangException(Term.A(Marker));
            case Late when Events.Count == 2:
                throw new ErlangException(Term.A(Second));
            case Fourth when Events.Count == 4:
                throw new ErlangException(Term.A(Fourth));
            case Late or Fourth or Identity:
                return value;
            case Split:
                return Events.Count == 1
                    ? await Call(Module, FromTerm, Term.A(Alpha))
                    : await Call(Module, Set, Term.List(Term.A(Beta)));
            case Singleton:
                return await Call(
                    Module,
                    FromExternal,
                    Term.List(await Call(Module, ToExternal, value)),
                    Term.List(Term.A(AtomType))
                );
            case First or Second:
                return await Call(
                    ErlangModule,
                    Element,
                    Term.I(op == First ? 1 : 2),
                    value
                );
            case Duplicate:
                Term first = await Call(
                    ErlangModule,
                    Element,
                    Term.I(1),
                    value
                );

                return Term.Tuple(first, first);
            case ReversePair:
                return Term.Tuple(await Call(
                    ErlangModule,
                    Element,
                    Term.I(2),
                    value
                ), await Call(
                    ErlangModule,
                    Element,
                    Term.I(1),
                    value
                ));
            case TypeError:
                return Term.Tuple();
            case Constant:
                return Term.A(ResultConstant);
            default:
                throw new InvalidDataException(UnknownCallback);
        }
    }
}
