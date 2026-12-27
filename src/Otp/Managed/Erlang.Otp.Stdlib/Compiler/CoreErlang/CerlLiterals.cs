// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlLiterals
{
    internal static async ValueTask<Term> Convert(CerlCall call)
    {
        switch (call.Name)
        {
            case CAtom or AnnCAtom:
                Term name = call[call.Arity - 1];
                Term atom = name is Atom ? name : await call.Primitive(call.Name == CAtom ? 812 : 821, ErlangAtomBifNames.ListToAtom, name);

                return Lit(atom, call.Arity == 1 ? Nil.Value : call[0]);
            case AtomName or AtomLit:
                Term text = await call.Primitive(855, ErlangAtomBifNames.AtomToList, call.Read(LiteralKind, 0, 844));

                return call.Name == AtomName ? text : IoLiteralWriter.Quoted(call.Context, text, '\'');
            case FloatLit:
                return await call.Primitive(790, ErlangFloatBifNames.ToList, call.Read(LiteralKind, 0, 779));
            case IntLit:
                return await call.Primitive(732, ErlangDataBifNames.IntegerToList, call.Read(LiteralKind, 0, 721));
            case CharLit:
                return IoLiteralWriter.Character(call.Context, call.Read(LiteralKind, 0, 947));
            case StringLit:
                return IoLiteralWriter.Quoted(call.Context, call.Read(LiteralKind, 0, 1033), '"');
            default:
                throw new ArgumentOutOfRangeException(nameof(call));
        }
    }

    private enum Step
    {
        Visit,
        Pair,
        Tuple,
        InvalidTail
    }

    private readonly record struct Work(
        Step Step,
        Term Source,
        CerlPath? Path = null,
        int Count = 0
    );

    // Post-order evaluation avoids a CLR call for each cons or tuple level.
    // Only cons and tuple skeletons are folded by cerl:fold_literal/1.
    internal static Term Fold(CerlCall call)
    {
        bool unfold = call.Name == UnfoldLiteral;
        if (unfold && call.CheckedType(509) != LiteralKind)
            return call[0];
        var pending = new Stack<Work>();
        var results = new Stack<Term>();
        pending.Push(new Work(Step.Visit, unfold ? Field(call[0]) : call[0]));
        while (pending.TryPop(out var work))
        {
            switch (work.Step)
            {
                case Step.Pair:
                    Term tail = results.Pop();
                    Term head = results.Pop();
                    results.Push(unfold
                        ? Node(
                            CCons,
                            Nil.Value,
                            head,
                            tail
                        )
                        : CerlConstruct.Pair(Annotations(work.Source), head, tail));
                    break;
                case Step.Tuple:
                    var members = new Term[work.Count];
                    for (int i = members.Length - 1; i >= 0; i--)
                        members[i] = results.Pop();
                    Term items = Cons.From(members);
                    results.Push(unfold
                        ? Node(CTuple, Nil.Value, items)
                        : CerlConstruct.MakeTuple(call.Context, Annotations(work.Source), items));
                    break;
                case Step.InvalidTail:
                    using (CerlPath.Enter(call.Context, work.Path))
                        throw CerlCall.Frame(work.Count == 0 ? InlinedFoldLiteralList : FoldLiteralList, 1, 487)
                            .Clause(call.Context, [work.Source]);
                case Step.Visit when unfold:
                    Expand(work.Source, pending, results);
                    break;
                case Step.Visit:
                    Collapse(
                        call,
                        work,
                        pending,
                        results
                    );
                    break;
            }
        }

        return unfold ? WithAnnotations(results.Pop(), Annotations(call[0])) : results.Pop();
    }

    private static void Expand(Term value, Stack<Work> pending, Stack<Term> results)
    {
        switch (value)
        {
            case Cons cell:
                pending.Push(new Work(Step.Pair, value));
                pending.Push(new Work(Step.Visit, cell.Tail));
                pending.Push(new Work(Step.Visit, cell.Head));
                break;
            case TupleTerm tuple:
                pending.Push(new Work(Step.Tuple, value, Count: tuple.Items.Count));
                for (int i = tuple.Items.Count - 1; i >= 0; i--)
                    pending.Push(new Work(Step.Visit, tuple.Items[i]));
                break;
            default:
                results.Push(Lit(value));
                break;
        }
    }

    private static void Collapse(
        CerlCall call,
        Work work,
        Stack<Work> pending,
        Stack<Term> results
    )
    {
        Term node = work.Source;
        switch (Kind(node))
        {
            case null:
                using (CerlPath.Enter(call.Context, CerlPath.Push(
                    work.Path,
                    FoldLiteral,
                    1,
                    477
                )))
                    RequireKind(call.Context, node);
                break;
            case ConsKind:
                pending.Push(new Work(Step.Pair, node));
                pending.Push(new Work(Step.Visit, Field(node, 1), CerlPath.Push(
                    work.Path,
                    FoldLiteral,
                    1,
                    482
                )));
                pending.Push(new Work(Step.Visit, Field(node), CerlPath.Push(
                    work.Path,
                    FoldLiteral,
                    1,
                    481
                )));
                break;
            case TupleKind:
                Term list = Field(node);
                List<Term> children = [];
                while (list is Cons cell)
                {
                    children.Add(cell.Head);
                    list = cell.Tail;
                }
                if (list is Nil)
                    pending.Push(new Work(Step.Tuple, node, Count: children.Count));
                else
                {
                    CerlPath? path = children.Count == 0 ? work.Path : CerlPath.Cell(
                        work.Path,
                        false,
                        children.Count,
                        false
                    );
                    pending.Push(new Work(
                        Step.InvalidTail,
                        list,
                        path,
                        children.Count
                    ));
                }
                for (int i = children.Count - 1; i >= 0; i--)
                    pending.Push(new Work(Step.Visit, children[i], CerlPath.Cell(
                        work.Path,
                        false,
                        i,
                        true
                    )));
                break;
            default:
                results.Push(node);
                break;
        }
    }
}
