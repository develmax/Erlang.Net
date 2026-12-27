// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlLists
{
    internal static Term Apply(CerlCall call)
    {
        switch (call.Name)
        {
            case ListLength:
                return Count(call);
            case ListElements:
                return Elements(call);
            case MakeList:
                return Build(
                    call.Context,
                    Nil.Value,
                    call[0],
                    call.Arity == 2 ? call[1] : Term.A(None)
                );
            case AnnMakeList or UpdateList:
                Term annotations = call.Name == AnnMakeList ? call[0] : call.Annotation(call[0]);

                return Build(
                    call.Context,
                    annotations,
                    call[1],
                    call.Arity == 3 ? call[2] : Term.A(None)
                );
            default:
                throw new ArgumentOutOfRangeException(nameof(call));
        }
    }

    private static Term Count(CerlCall call)
    {
        int count = 0;
        Term cursor = call[0];
        while (Kind(cursor) == ConsKind)
        {
            count++;
            cursor = Field(cursor, 1);
        }
        var countCall = new CerlCall(call.Context, ListLength, [cursor, Term.I(count)]);
        if (Value(cursor) is not Term list)
            throw countCall.Clause(1286);

        return countCall.Length(list, 1289, count);
    }

    private static Term Elements(CerlCall call)
    {
        List<Term> result = [];
        Term node = call[0];
        while (Kind(node) == ConsKind)
        {
            result.Add(Field(node));
            node = Field(node, 1);
        }
        int explicitCells = result.Count;
        if (Value(node) is not Term tail)
        {
            using var continuation = explicitCells == 0 ? null : call.At(1259).Enter(call.Context);

            throw call.At(1258).Clause(call.Context, [node]);
        }
        while (tail is Cons cell)
        {
            result.Add(Lit(cell.Head));
            tail = cell.Tail;
        }
        if (tail is not Nil)
        {
            using var outer = explicitCells == 0 ? null : call.At(1259).Enter(call.Context);
            using var inner = explicitCells == result.Count ? null : CerlCall.Frame(AbstractList, 1, 1264).Enter(call.Context);

            throw CerlCall.Frame(AbstractList, 1, 1263).Clause(call.Context, [tail]);
        }

        return Cons.From(result);
    }

    internal static Term Build(
        ProcessContext context,
        Term annotations,
        Term elements,
        Term tail
    )
    {
        List<Term> heads = [];
        while (elements is Cons cell)
        {
            heads.Add(cell.Head);
            elements = cell.Tail;
        }
        if (elements is not Nil)
        {
            using var continuation = heads.Count == 0 ? null : CerlCall.Frame(AnnMakeList, 3, 1311).Enter(context);
            Term current = heads.Count == 0 ? annotations : Nil.Value;

            throw CerlCall.Frame(AnnMakeList, 3, 1340).Clause(context, [current, elements, tail]);
        }

        Term node = tail is Atom { Name: None } ? Lit(Nil.Value, heads.Count == 0 ? annotations : Nil.Value) : tail;
        for (int i = heads.Count - 1; i >= 0; i--)
            node = CerlConstruct.Pair(i == 0 ? annotations : Nil.Value, heads[i], node);

        return node;
    }
}
