// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;
using static Erlang.SofsRows;
using D = Erlang.DigraphNames;

namespace Erlang;

// Use only explicitly selected digraph exports in the calling actor. A
// graph's ETS ownership must survive return from family_to_digraph.
internal static class SofsDigraph
{
    private static ValueTask<Term> Graph(SofsCall call, string operation, params Term[] args)
        => call.Context.Runtime.Modules.Call(
            call.Context,
            DigraphLibraryNames.Graph,
            operation,
            args
        );

    internal static async ValueTask<Term> Create(SofsCall call)
    {
        var family = call.Read(0);
        if (!family.Untyped && !SofsFamilies.IsFamilyType(family.Kind))
            throw call.Error(call.Arity == 1 ? 2878 : 2918);

        Term graph;
        if (call.Arity == 1)
            graph = await Graph(call, D.New);
        else
        {
            try
            {
                graph = await Graph(call, D.New, call[1]);
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
            {
                throw call.Error(2930);
            }
        }

        foreach (var (source, targets) in Rows(family.Data))
        {
            await call.Context.ReduceAsync();
            await Graph(
                call,
                D.AddVertex,
                graph,
                source
            );
            foreach (Term target in Cons.Items(targets))
            {
                await Graph(
                    call,
                    D.AddVertex,
                    graph,
                    target
                );
                Term result = await Graph(
                    call,
                    D.AddEdge,
                    graph,
                    source,
                    target
                );
                if (result is TupleTerm { Items: [Atom { Name: ErlangExceptionClasses.Error }, TupleTerm { Items: [Atom { Name: D.BadEdge }, _] }] })
                {
                    await Graph(call, D.Delete, graph);

                    throw call.Error(2927, Cyclic);
                }
            }
        }

        return graph;
    }

    internal static async ValueTask<Term> Read(SofsCall call)
    {
        Term kind = Term.Tuple(Scalar, Term.List(Scalar));
        if (call.Arity == 2)
        {
            if (call[1] is not Cons { Tail: Nil } list || !Valid(list) || !SofsFamilies.IsFamilyType(list.Head))
                throw call.Error(2981);
            kind = list.Head;
        }
        try
        {
            Term vertices = await Graph(call, D.Vertices, call[0]);
            Term last = vertices;
            var rows = new List<Term>();
            foreach (Term vertex in Cons.Items(vertices).OrderBy(static key => key))
            {
                if (last.NumericEquals(vertex))
                    throw Invalid();
                last = vertex;
                Term values = await Graph(
                    call,
                    D.OutNeighbours,
                    call[0],
                    vertex
                );
                rows.Add(Term.Tuple(vertex, Cons.From(Cons.Items(values).OrderBy(static value => value))));
            }

            return new SofsValue(Cons.From(rows), kind).Export();
        }
        catch (ErlangException)
        {
            throw call.Error(call.Arity == 1 ? 2940 : 2978);
        }
    }
}
