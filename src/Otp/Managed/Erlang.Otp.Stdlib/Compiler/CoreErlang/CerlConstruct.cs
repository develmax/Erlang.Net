// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlConstruct
{
    internal static Term Create(CerlCall call)
    {
        // update_c_tuple checks the element list before reading annotations.
        if (call.Name is CTuple or AnnCTuple or UpdateCTuple)
        {
            int line = call.Name == CTuple ? 1812 : call.Name == AnnCTuple ? 1825 : 1838;
            Term elements = call[call.Arity - 1];
            bool literal = IsLiteralList(call, elements, line);
            Term annotations = call.Name == CTuple ? Nil.Value : call.Name == AnnCTuple ? call[0] : call.Annotation(call[0]);

            return TupleNode(annotations, elements, literal);
        }
        if (call.Name == UpdateCRecord && Kind(call[0]) != RecordKind)
            throw call.Clause(1718);
        if (call.Name == UpdateCRecordPair && Kind(call[0]) != RecordPairKind)
            throw call.InvalidRecord(1789, call[0]);
        if (call is { Name: UpdateCFname, Arity: 2 })
        {
            if (Kind(call[0]) != VarKind || Field(call[0]) is not TupleTerm { Items.Count: 2 } pair)
                throw call.Clause(2023);

            return Node(CVar, Annotations(call[0]), Term.Tuple(call[1], pair.Items[1]));
        }

        int offset = call.Name switch
        {
            Abstract or CAlias or CApply or CBinary or CBitstr or CCall or CCase or CCatch or CChar or CClause
                or CCons or CConsSkel or CFloat or CFname or CFun or CInt or CLet or CLetrec or CModule or CNil
                or CPrimop or CReceive or CRecord or CRecordPair or CSeq or CString or CTry or CTupleSkel
                or CValues or CVar => 0,
            _ => 1
        };
        Term ann = call.Name switch
        {
            UpdateCAlias or UpdateCApply or UpdateCBinary or UpdateCBitstr or UpdateCCall or UpdateCCase or UpdateCCatch
                or UpdateCClause or UpdateCCons or UpdateCConsSkel or UpdateCFname or UpdateCFun or UpdateCLet
                or UpdateCLetrec or UpdateCModule or UpdateCPrimop or UpdateCReceive or UpdateCRecord or UpdateCRecordPair
                or UpdateCSeq or UpdateCTry or UpdateCTupleSkel or UpdateCValues or UpdateCVar => call.Annotation(call[0]),
            _ => offset == 0 ? Nil.Value : call[0]
        };
        Term[] values = call.Args.Skip(offset).ToArray();
        switch (call.Name)
        {
            case CNil or AnnCNil:
                return Lit(Nil.Value, ann);
            case CChar when values[0] is not Integer integer || integer.Value < 0:
                throw call.Clause(894);
            case Abstract or AnnAbstract or CChar or AnnCChar or CFloat or AnnCFloat or CInt or AnnCInt or CString or AnnCString:
                return Lit(values[0], ann);
            case CFname or AnnCFname or UpdateCFname:
                return Node(CVar, ann, Term.Tuple(values));
            case CCons or AnnCCons or UpdateCCons:
                return Pair(ann, values[0], values[1]);
            case CConsSkel or AnnCConsSkel or UpdateCConsSkel:
                return Node(CCons, ann, values);
            case CTupleSkel or AnnCTupleSkel or UpdateCTupleSkel:
                return Node(CTuple, ann, values);
            case CModule or AnnCModule or UpdateCModule:
                return Node(CModule, ann, values.Length == 3 ? [values[0], values[1], Nil.Value, values[2]] : values);
            case CClause or AnnCClause or UpdateCClause:
                return Node(CClause, ann, values.Length == 2 ? [values[0], Lit(CoreModules.Boolean(true)), values[1]] : values);
            case CReceive or AnnCReceive or UpdateCReceive:
                return Node(CReceive, ann, values.Length == 1 ? [values[0], Lit(Term.A(NoTimeout)), Lit(CoreModules.Boolean(true))] : values);
            case CRecord or AnnCRecord or UpdateCRecord:
                return Node(CRecord, ann, values.Length == 2 ? [Lit(Term.A(DefaultRecordArg)), .. values] : values);
            case CRecordPair or AnnCRecordPair or UpdateCRecordPair:
                return Node(CRecordPair, ann, values);
            case CBitstr or AnnCBitstr or UpdateCBitstr:
                Term[] parts = values.Length switch
                {
                    3 => [values[0], Lit(Term.A(AllBits)), Lit(Term.I(1)), values[1], values[2]],
                    4 => [values[0], values[1], Lit(Term.I(1)), values[2], values[3]],
                    _ => values
                };

                return Node(CBitstr, ann, parts);
        }

        string tag = call.Name switch
        {
            CAlias or AnnCAlias or UpdateCAlias => CAlias,
            CApply or AnnCApply or UpdateCApply => CApply,
            CBinary or AnnCBinary or UpdateCBinary => CBinary,
            CCall or AnnCCall or UpdateCCall => CCall,
            CCase or AnnCCase or UpdateCCase => CCase,
            CCatch or AnnCCatch or UpdateCCatch => CCatch,
            CFun or AnnCFun or UpdateCFun => CFun,
            CLet or AnnCLet or UpdateCLet => CLet,
            CLetrec or AnnCLetrec or UpdateCLetrec => CLetrec,
            CPrimop or AnnCPrimop or UpdateCPrimop => CPrimop,
            CSeq or AnnCSeq or UpdateCSeq => CSeq,
            CTry or AnnCTry or UpdateCTry => CTry,
            CValues or AnnCValues or UpdateCValues => CValues,
            CVar or AnnCVar or UpdateCVar => CVar,
            _ => throw new ArgumentOutOfRangeException(nameof(call))
        };

        return Node(tag, ann, values);
    }

    internal static Term Pair(Term annotations, Term head, Term tail)
        => Value(head) is Term h && Value(tail) is Term t
            ? Lit(new Cons(h, t), annotations)
            : Node(
                CCons,
                annotations,
                head,
                tail
            );

    internal static Term MakeTuple(ProcessContext context, Term annotations, Term elements)
    {
        var call = new CerlCall(context, AnnCTuple, [annotations, elements]);

        return TupleNode(annotations, elements, IsLiteralList(call, elements, 1825));
    }

    private static bool IsLiteralList(CerlCall call, Term items, int line)
    {
        while (items is Cons cell)
        {
            if (Kind(cell.Head) != LiteralKind)
                return false;
            items = cell.Tail;
        }
        if (items is Nil)
            return true;

        using var frame = call.At(line).Enter(call.Context);

        throw CerlCall.Frame(IsLitList, 1, 4238).Clause(call.Context, [items]);
    }

    private static Term TupleNode(Term annotations, Term elements, bool literal)
        => literal
            ? Lit(new TupleTerm(Cons.Items(elements).Select(item => Field(item))), annotations)
            : Node(CTuple, annotations, elements);
}
