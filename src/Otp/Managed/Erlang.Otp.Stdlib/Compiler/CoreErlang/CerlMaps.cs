// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlMaps
{
    internal static Term EmptyMap() => Lit(new MapTerm([]));

    internal static Term Apply(CerlCall call)
    {
        Term source = call[0];
        switch (call.Name)
        {
            case CMap:
                return Build(
                    call.Context,
                    Nil.Value,
                    call.Arity == 1 ? EmptyMap() : source,
                    call[call.Arity - 1]
                );
            case AnnCMap:
                return Build(
                    call.Context,
                    source,
                    call.Arity == 2 ? EmptyMap() : call[1],
                    call[call.Arity - 1]
                );
            case CMapPattern or AnnCMapPattern:
                return Node(
                    CMap,
                    call.Arity == 1 ? Nil.Value : source,
                    EmptyMap(),
                    call[call.Arity - 1],
                    CoreModules.Boolean(true)
                );
            case UpdateCMap:
                if (Kind(source) != MapKind)
                    throw call.Clause(1556);
                if (Field(source, 2) is Atom { Name: ErlangBooleanAtoms.True })
                    return Node(
                        CMap,
                        Annotations(source),
                        call[1],
                        call[2],
                        CoreModules.Boolean(true)
                    );
                if (Field(source, 2) is Atom { Name: ErlangBooleanAtoms.False })
                    return Build(
                        call.Context,
                        Annotations(source),
                        call[1],
                        call[2]
                    );

                throw call.Clause(1556);
            case CMapPair or CMapPairExact:
                return Node(
                    CMapPair,
                    Nil.Value,
                    Lit(Term.A(call.Name == CMapPair ? Assoc : Exact)),
                    source,
                    call[1]
                );
            case UpdateCMapPair or AnnCMapPair:
                return Node(
                    CMapPair,
                    call.Name == UpdateCMapPair ? call.Annotation(source) : source,
                    call[1],
                    call[2],
                    call[3]
                );
            case MapArg:
                if (Value(source) is MapTerm)
                    return Lit(new MapTerm([]), Annotations(source));

                return call.Match(MapKind, 0, 1457);
            case MapEs:
                if (Value(source) is MapTerm map)
                    return Elements(call.Context, map, Annotations(source));

                return call.Match(MapKind, 1, 1440);
            default:
                throw new ArgumentOutOfRangeException(nameof(call));
        }
    }

    private static Term Elements(ProcessContext context, MapTerm map, Term annotations)
    {
        Term operation = Lit(Term.A(Assoc), annotations);
        var entries = MapIteration.Entries(map, context.Runtime);

        return Cons.From(entries.Select(entry => Node(
            CMapPair,
            annotations,
            operation,
            Lit(entry.Key, annotations),
            Lit(entry.Value, annotations)
        )));
    }

    internal static Term Build(
        ProcessContext context,
        Term annotations,
        Term argument,
        Term entries
    )
    {
        if (Value(argument) is MapTerm map && Update(context, map, entries) is MapTerm literal)
            return Lit(literal, annotations);

        return Node(
            CMap,
            annotations,
            argument,
            entries,
            CoreModules.Boolean(false)
        );
    }

    // On the first dynamic entry or missing exact key retain all of the
    // original pairs, including those already visited during folding.
    private static MapTerm? Update(ProcessContext context, MapTerm map, Term entries)
    {
        while (entries is Cons cell && Kind(cell.Head) == MapPairKind
            && Value(Field(cell.Head)) is Atom { Name: Assoc or Exact } op)
        {
            Term? key = Value(Field(cell.Head, 1));
            Term? value = Value(Field(cell.Head, 2));
            if (key is null || value is null || op.Name == Exact && !map.TryGet(key, out _))
                return null;
            map = MapOperations.Put(
                key,
                value,
                map,
                runtime: context.Runtime
            );
            entries = cell.Tail;
        }
        if (entries is Nil)
            return map;

        using var continuation = CerlCall.Frame(AnnCMap, 3, 1507).Enter(context);

        throw CerlCall.Frame(UpdateMapLiteral, 2, 1524).Clause(context, [entries, map]);
    }
}
