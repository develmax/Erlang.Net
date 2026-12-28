// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlData
{
    internal static Term Read(CerlCall call)
    {
        Term node = call[0];
        string? kind = Kind(node);
        Term? value = Value(node);
        bool cons = kind == ConsKind || value is Cons;
        bool tuple = kind == TupleKind || value is TupleTerm;
        switch (call.Name)
        {
            case DataType:
                if (cons)
                    return Term.A(ConsKind);
                if (tuple)
                    return Term.A(TupleKind);

                return value is not null ? Term.Tuple(Term.A(Atomic), value) : throw call.Clause(3687);
            case DataArity:
                if (cons)
                    return Term.I(2);
                if (kind == TupleKind)
                    return call.Length(Field(node), 3750);
                if (value is null)
                    throw call.Clause(3738);

                return Term.I(value is TupleTerm items ? items.Items.Count : 0);
            case DataEs:
                if (kind == ConsKind)
                    return Term.List(Field(node), Field(node, 1));
                if (value is Cons pair)
                    return Term.List(Lit(pair.Head), Lit(pair.Tail));
                if (tuple)
                    return Elements(node, value);

                return value is not null ? Nil.Value : throw call.Clause(3714);
            case ConsHd or ConsTl:
                bool head = call.Name == ConsHd;
                if (kind == ConsKind)
                    return Field(node, head ? 0 : 1);
                if (value is Cons cell)
                    return Lit(head ? cell.Head : cell.Tail);

                throw call.Clause(head ? 1192 : 1207);
            case TupleArity:
                if (kind == TupleKind)
                    return call.Length(Field(node), 1926);

                return value is TupleTerm literal ? Term.I(literal.Items.Count) : throw call.Clause(1925);
            case TupleEs:
                if (tuple)
                    return Elements(node, value);
                if (value is not null)
                    throw call.BadArgument(1912, ErlangBasicBifNames.TupleToList, value);

                throw call.Clause(1909);
            default:
                throw new ArgumentOutOfRangeException(nameof(call));
        }
    }

    private static Term Elements(Term node, Term? literal)
        => literal is TupleTerm tuple ? Cons.From(tuple.Items.Select(Lit)) : Field(node);

    internal static Term Create(CerlCall call)
    {
        Term annotations = call.Name switch
        {
            UpdateData or UpdateDataSkel => call.Annotation(call[0]),
            AnnMakeData or AnnMakeDataSkel => call[0],
            _ => Nil.Value
        };
        bool skeleton = call.Name is MakeDataSkel or UpdateDataSkel or AnnMakeDataSkel;
        Term kind = call[call.Arity - 2];
        Term elements = call[call.Arity - 1];
        if (kind is TupleTerm { Items.Count: 2 } atomic && atomic.Items[0] is Atom { Name: Atomic } && elements is Nil)
            return Lit(atomic.Items[1], annotations);
        if (kind is Atom { Name: ConsKind } && Unpack(elements, 2, out var pair))
            return skeleton ? Node(CCons, annotations, pair) : CerlConstruct.Pair(annotations, pair[0], pair[1]);
        if (kind is Atom { Name: TupleKind })
            return skeleton ? Node(CTuple, annotations, elements) : CerlConstruct.MakeTuple(call.Context, annotations, elements);

        var frame = CerlCall.Frame(skeleton ? AnnMakeDataSkel : AnnMakeData, 3, skeleton ? 3802 : 3774);

        throw frame.Clause(call.Context, [annotations, kind, elements]);
    }
}
