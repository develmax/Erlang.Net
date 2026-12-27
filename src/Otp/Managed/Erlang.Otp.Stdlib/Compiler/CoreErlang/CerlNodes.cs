// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;

namespace Erlang;

internal static class CerlNodes
{
    // All records in core_parse.hrl start with the tag and annotations.
    internal const int AnnotationElement = 2;
    internal const int AnnotationIndex = AnnotationElement - 1;
    internal const int FirstField = AnnotationIndex + 1;

    internal static string? Kind(Term node)
    {
        if (node is not TupleTerm tuple || tuple.Items.Count <= AnnotationElement || tuple.Items[0] is not Atom tag)
            return null;

        return (tag.Name, tuple.Items.Count) switch
        {
            (CAlias, 4) => AliasKind,
            (CApply, 4) => ApplyKind,
            (CBinary, 3) => BinaryKind,
            (CBitstr, 7) => BitstrKind,
            (CCall, 5) => CallKind,
            (CCase, 4) => CaseKind,
            (CCatch, 3) => CatchKind,
            (CClause, 5) => ClauseKind,
            (CCons, 4) => ConsKind,
            (CFun, 4) => FunKind,
            (CLet, 5) => LetKind,
            (CLetrec, 4) => LetrecKind,
            (LiteralTag, 3) => LiteralKind,
            (CMap, 5) => MapKind,
            (CMapPair, 5) => MapPairKind,
            (CRecord, 5) => RecordKind,
            (CRecordPair, 4) => RecordPairKind,
            (CModule, 6) => ModuleKind,
            (OpaqueTag, 3) => OpaqueKind,
            (CPrimop, 4) => PrimopKind,
            (CReceive, 5) => ReceiveKind,
            (CSeq, 4) => SeqKind,
            (CTry, 7) => TryKind,
            (CTuple, 3) => TupleKind,
            (CValues, 3) => ValuesKind,
            (CVar, 3) => VarKind,
            _ => null
        };
    }

    internal static string RequireKind(ProcessContext context, Term node)
        => Kind(node) ?? throw new CollectionFrame(
            Module,
            NodeType,
            1,
            262
        ).Clause(context, [node]);

    internal static Term Field(Term node, int field = 0) => ((TupleTerm)node).Items[FirstField + field];

    internal static Term Annotations(Term node) => ((TupleTerm)node).Items[AnnotationIndex];

    internal static Term WithAnnotations(Term node, Term annotations)
    {
        Term[] items = ((TupleTerm)node).Items.ToArray();
        items[AnnotationIndex] = annotations;

        return new TupleTerm(items);
    }

    internal static Term Node(string tag, Term annotations, params Term[] fields)
        => Term.Tuple([Term.A(tag), annotations, .. fields]);

    internal static Term Lit(Term value) => Lit(value, Nil.Value);

    internal static Term Lit(Term value, Term annotations)
        => Term.Tuple(Term.A(LiteralTag), annotations, value);

    internal static Term? Value(Term node) => Kind(node) == LiteralKind ? Field(node) : null;

    internal static bool Unpack(Term term, int count, out Term[] items)
    {
        items = new Term[count];
        for (int i = 0; i < count; i++)
        {
            if (term is not Cons cell)
                return false;
            items[i] = cell.Head;
            term = cell.Tail;
        }

        return term is Nil;
    }
}
