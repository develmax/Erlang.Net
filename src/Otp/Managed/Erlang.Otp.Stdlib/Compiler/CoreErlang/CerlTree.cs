// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlTree
{
    private enum Group
    {
        Single,
        Sequence,
        Pairs
    }

    private sealed record Layout(string Tag, params Group[] Groups);

    private static Layout? LayoutOf(string kind) => kind switch
    {
        AliasKind => new(CAlias, Group.Single, Group.Single),
        ApplyKind => new(CApply, Group.Single, Group.Sequence),
        BinaryKind => new(CBinary, Group.Sequence),
        BitstrKind => new(
            CBitstr,
            Group.Single,
            Group.Single,
            Group.Single,
            Group.Single,
            Group.Single
        ),
        CallKind => new(
            CCall,
            Group.Single,
            Group.Single,
            Group.Sequence
        ),
        CaseKind => new(CCase, Group.Single, Group.Sequence),
        CatchKind => new(CCatch, Group.Single),
        ClauseKind => new(
            CClause,
            Group.Sequence,
            Group.Single,
            Group.Single
        ),
        ConsKind => new(CCons, Group.Single, Group.Single),
        FunKind => new(CFun, Group.Sequence, Group.Single),
        LetKind => new(
            CLet,
            Group.Sequence,
            Group.Single,
            Group.Single
        ),
        LetrecKind => new(CLetrec, Group.Pairs, Group.Single),
        MapPairKind => new(
            CMapPair,
            Group.Single,
            Group.Single,
            Group.Single
        ),
        ModuleKind => new(
            CModule,
            Group.Single,
            Group.Sequence,
            Group.Pairs,
            Group.Pairs
        ),
        PrimopKind => new(CPrimop, Group.Single, Group.Sequence),
        ReceiveKind => new(
            CReceive,
            Group.Sequence,
            Group.Single,
            Group.Single
        ),
        SeqKind => new(CSeq, Group.Single, Group.Single),
        TryKind => new(
            CTry,
            Group.Single,
            Group.Sequence,
            Group.Single,
            Group.Sequence,
            Group.Single
        ),
        TupleKind => new(CTuple, Group.Sequence),
        ValuesKind => new(CValues, Group.Sequence),
        _ => null
    };

    internal static Term Apply(CerlCall call)
    {
        if (call.Name == Subtrees)
            return Groups(call);
        Term annotations = call.Name switch
        {
            MakeTree => Nil.Value,
            AnnMakeTree => call[0],
            _ => call.Annotation(call[0])
        };
        Term type = call is { Name: UpdateTree, Arity: 2 } ? Term.A(call.CheckedType(3955)) : call[call.Arity - 2];
        Term groups = call[call.Arity - 1];

        return Rebuild(
            call.Context,
            annotations,
            type,
            groups
        );
    }

    private static Term Groups(CerlCall call)
    {
        Term node = call[0];
        string kind = call.CheckedType(303);
        switch (kind)
        {
            case LiteralKind or VarKind:
                return Nil.Value;
            case RecordKind:
                return Term.List(Field(node, 2));
            case RecordPairKind:
                return Term.List(Term.List(Field(node)), Term.List(Field(node, 1)));
            case MapKind:
                return Term.List(Field(node, 1));
        }

        var layout = LayoutOf(kind) ?? throw call.At(3883).Case(call.Context, Term.A(kind));
        var result = new Term[layout.Groups.Length];
        for (int i = 0; i < layout.Groups.Length; i++)
        {
            Term value = Field(node, i);
            result[i] = layout.Groups[i] switch
            {
                Group.Single => Term.List(value),
                Group.Pairs => Flatten(call, value, kind == LetrecKind ? 3933 : i == 2 ? 3936 : 3937),
                _ => value
            };
        }

        return Cons.From(result);
    }

    // The record nodes are intentionally not accepted by ann_make_tree/3
    // in OTP 29.2.1, although subtrees/1 can decompose both.
    private static Term Rebuild(
        ProcessContext context,
        Term annotations,
        Term type,
        Term groups
    )
    {
        ErlangException Invalid() => CerlCall.Frame(AnnMakeTree, 3, 4013).Clause(context, [annotations, type, groups]);

        if (type is not Atom atom)
            throw Invalid();
        if (atom.Name == MapKind)
        {
            if (Unpack(groups, 1, out var single))
                return CerlMaps.Build(
                    context,
                    annotations,
                    CerlMaps.EmptyMap(),
                    single[0]
                );
            if (Unpack(groups, 2, out var update) && update[0] is Cons { Tail: Nil } argument)
                return CerlMaps.Build(
                    context,
                    annotations,
                    argument.Head,
                    update[1]
                );

            throw Invalid();
        }

        var layout = LayoutOf(atom.Name);
        if (layout is null || !Unpack(groups, layout.Groups.Length, out var values))
            throw Invalid();
        for (int i = 0; i < values.Length; i++)
        {
            if (layout.Groups[i] != Group.Single)
                continue;
            if (values[i] is not Cons { Tail: Nil } cell)
                throw Invalid();
            values[i] = cell.Head;
        }
        // Fold pairs only after all list patterns have matched.
        for (int i = 0; i < values.Length; i++)
        {
            if (layout.Groups[i] == Group.Pairs)
                values[i] = PairUp(context, values[i]);
        }

        return atom.Name switch
        {
            ConsKind => CerlConstruct.Pair(annotations, values[0], values[1]),
            TupleKind => CerlConstruct.MakeTuple(context, annotations, values[0]),
            _ => Node(layout.Tag, annotations, values)
        };
    }

    private static Term Flatten(CerlCall call, Term pairs, int line)
    {
        List<Term> items = [];
        while (pairs is Cons cell && cell.Head is TupleTerm { Items.Count: 2 } pair)
        {
            items.Add(pair.Items[0]);
            items.Add(pair.Items[1]);
            pairs = cell.Tail;
        }
        if (pairs is Nil)
            return Cons.From(items);

        using var caller = call.At(line).Enter(call.Context);
        using var previous = items.Count == 0 ? null : CerlCall.Frame(UnfoldTuples, 1, 4294).Enter(call.Context);

        throw CerlCall.Frame(UnfoldTuples, 1, 4293).Clause(call.Context, [pairs]);
    }

    private static Term PairUp(ProcessContext context, Term items)
    {
        List<Term> pairs = [];
        while (items is Cons { Tail: Cons next } cell)
        {
            pairs.Add(Term.Tuple(cell.Head, next.Head));
            items = next.Tail;
        }
        if (items is Nil)
            return Cons.From(pairs);

        using var caller = pairs.Count == 0 ? null : CerlCall.Frame(AnnMakeTree, 3, 4299).Enter(context);
        using var previous = pairs.Count <= 1 ? null : CerlCall.Frame(FoldTuples, 1, 4299).Enter(context);

        throw CerlCall.Frame(pairs.Count == 0 ? InlinedFoldTuples : FoldTuples, 1, 4298).Clause(context, [items]);
    }
}
