// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using System.Runtime.CompilerServices;
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal sealed class CerlMeta(ProcessContext context)
{
    private enum Step
    {
        Visit,
        Annotate,
        Call,
        Tuple,
        List,
        InvalidTail,
        InvalidDefinition
    }

    private readonly record struct Work(
        Step Step,
        Term Source,
        CerlPath? Path = null,
        int Count = 0
    );

    private readonly Stack<Work> pending = new();
    private readonly Stack<Term> results = new();

    internal static ValueTask<Term> Build(CerlCall call) => new CerlMeta(call.Context).Transform(call[0]);

    private async ValueTask<Term> Transform(Term root)
    {
        pending.Push(new Work(Step.Visit, root));
        while (pending.TryPop(out Work work))
        {
            switch (work.Step)
            {
                case Step.Visit:
                    await Visit(work.Source, work.Path);
                    break;
                case Step.Annotate:
                    results.Push(Invoke(SetAnn, results.Pop(), Lit(work.Source)));
                    break;
                case Step.Call:
                    results.Push(Invoke(((Atom)work.Source).Name, Pop(work.Count)));
                    break;
                case Step.List:
                    results.Push(CerlLists.Build(
                        context,
                        Nil.Value,
                        Cons.From(Pop(work.Count)),
                        Term.A(None)
                    ));
                    break;
                case Step.Tuple:
                    Term right = results.Pop();
                    Term left = results.Pop();
                    results.Push(CerlConstruct.MakeTuple(context, Nil.Value, Term.List(left, right)));
                    break;
                case Step.InvalidTail:
                    using (CerlPath.Enter(context, work.Path))
                        throw CerlCall.Frame(work.Count == 0 ? InlinedMetaList : MetaList, 1, 4216)
                            .Clause(context, [work.Source]);
                case Step.InvalidDefinition:
                    throw DefinitionError(work);
            }
        }

        return results.Pop();
    }

    private Term[] Pop(int count)
    {
        var args = new Term[count];
        for (int i = count - 1; i >= 0; i--)
            args[i] = results.Pop();

        return args;
    }

    private static Term Invoke(string name, params Term[] args)
        => Node(
            CCall,
            Nil.Value,
            Lit(Term.A(Module)),
            Lit(Term.A(name)),
            Cons.From(args)
        );

    private async ValueTask Visit(Term node, CerlPath? path)
    {
        string? kind = Kind(node);
        if (kind is null)
        {
            using var callers = CerlPath.Enter(context, CerlPath.Push(
                path,
                Meta,
                1,
                4082
            ));
            kind = RequireKind(context, node);
        }
        Term annotations = Annotations(node);
        if (kind == VarKind && annotations is not Nil)
        {
            using var callers = CerlPath.Enter(context, path);
            Term marker = Term.A(MetaVar);
            Term found;
            using (CerlCall.Frame(Meta, 1, 4084).Enter(context))
                found = await context.Runtime.Modules.Call(
                    context,
                    ListModuleNames.Module,
                    ListModuleNames.Member,
                    [marker, annotations]
                );
            if (found is Atom { Name: ErlangBooleanAtoms.True })
            {
                using var frame = CerlCall.Frame(Meta, 1, 4091).Enter(context);
                Term rest = await context.Runtime.Modules.Call(
                    context,
                    ListModuleNames.Module,
                    ListModuleNames.Delete,
                    [marker, annotations]
                );
                results.Push(WithAnnotations(node, rest));

                return;
            }
        }
        if (annotations is not Nil)
        {
            pending.Push(new Work(Step.Annotate, annotations));
            path = CerlPath.Push(
                path,
                Meta0,
                2,
                4102
            );
        }

        switch (kind)
        {
            case LiteralKind:
                results.Push(Field(node) switch
                {
                    Atom => Invoke(CAtom, node),
                    Integer => Invoke(CInt, node),
                    FloatTerm => Invoke(CFloat, node),
                    Nil => Invoke(CNil),
                    _ => Invoke(Abstract, node)
                });
                break;
            case VarKind:
                results.Push(Invoke(CVar, Lit(Field(node))));
                break;
            case ConsKind:
                Split(node, path);
                break;
            default:
                Schedule(kind, node, path);
                break;
        }
    }

    private void Split(Term node, CerlPath? path)
    {
        List<Term> heads = [Field(node)];
        Term tail = Field(node, 1);
        while (Kind(tail) == ConsKind && Annotations(tail) is Nil)
        {
            heads.Add(Field(tail));
            tail = Field(tail, 1);
        }
        if (Kind(tail) is null)
        {
            using var callers = CerlPath.Enter(context, CerlPath.Push(
                path,
                Meta1,
                2,
                4222
            ));
            var split = new CerlCall(context, SplitList, [tail, Nil.Value]);
            split.Annotation(tail);
            split.CheckedType(4226);
        }

        bool single = heads.Count == 1;
        pending.Push(new Work(Step.Call, Term.A(single ? CCons : MakeList), Count: 2));
        VisitLater(tail, path, single ? 4142 : 4145);
        if (single)
            VisitLater(heads[0], path, 4142);
        else
            VisitList(Cons.From(heads), path);
    }

    // The OTP compiler inlines list traversals and multiple child calls can
    // share a source line. A distinct call site keeps adjacent continuations
    // separate. Only the OTP source line goes into the observable stack.
    private void VisitLater(
        Term node,
        CerlPath? path,
        int line,
        [CallerLineNumber] int site = 0
    )
        => pending.Push(new Work(Step.Visit, node, CerlPath.Push(
            path,
            Meta1,
            2,
            line,
            site
        )));

    private void VisitList(Term list, CerlPath? path, [CallerLineNumber] int site = 0)
    {
        List<Term> items = [];
        while (list is Cons cell)
        {
            items.Add(cell.Head);
            list = cell.Tail;
        }
        if (list is Nil)
            pending.Push(new Work(Step.List, Nil.Value, Count: items.Count));
        else
        {
            var caller = items.Count == 0 ? path : CerlPath.Cell(
                path,
                true,
                items.Count,
                false,
                site
            );
            pending.Push(new Work(
                Step.InvalidTail,
                list,
                caller,
                items.Count
            ));
        }
        for (int i = items.Count - 1; i >= 0; i--)
            pending.Push(new Work(Step.Visit, items[i], CerlPath.Cell(
                path,
                true,
                i,
                true,
                site
            )));
    }

    private static string Comprehension(int line) => line switch
    {
        4202 => MetaLetrecComprehension,
        4209 => MetaAttributesComprehension,
        4211 => MetaDefinitionsComprehension,
        _ => throw new ArgumentOutOfRangeException(nameof(line))
    };

    private void VisitDefinitions(Term list, CerlPath? path, int line)
    {
        List<TupleTerm> pairs = [];
        while (list is Cons cell && cell.Head is TupleTerm { Items.Count: 2 } pair)
        {
            pairs.Add(pair);
            list = cell.Tail;
        }
        var caller = CerlPath.Push(
            path,
            Meta1,
            2,
            line
        );
        string name = Comprehension(line);
        var previous = CerlPath.Push(
            caller,
            name,
            1,
            line
        );
        if (list is Nil)
            pending.Push(new Work(Step.List, Nil.Value, Count: pairs.Count));
        else
            pending.Push(new Work(
                Step.InvalidDefinition,
                list,
                pairs.Count == 0 ? caller : previous,
                line
            ));
        for (int i = pairs.Count - 1; i >= 0; i--)
        {
            var action = CerlPath.Push(
                i == 0 ? caller : previous,
                name,
                1,
                line - 1
            );
            pending.Push(new Work(Step.Tuple, Nil.Value));
            pending.Push(new Work(Step.Visit, pairs[i].Items[1], action));
            pending.Push(new Work(Step.Visit, pairs[i].Items[0], action));
        }
    }

    private ErlangException DefinitionError(Work work)
    {
        Term reason = work.Source is Cons cell
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), cell.Head)
            : Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), work.Source);
        using var callers = CerlPath.Enter(context, work.Path);

        return CerlCall.Frame(Comprehension(work.Count), 1, work.Count).Error(context, reason);
    }

    // Push in reverse so evaluation visits each child from left to right,
    // retaining the exact source continuation on a failing descendant.
    private void Schedule(string kind, Term node, CerlPath? path)
    {
        switch (kind)
        {
            case ValuesKind:
                pending.Push(new Work(Step.Call, Term.A(CValues), Count: 1));
                VisitList(Field(node, 0), path);
                break;
            case BinaryKind:
                pending.Push(new Work(Step.Call, Term.A(CBinary), Count: 1));
                VisitList(Field(node, 0), path);
                break;
            case BitstrKind:
                pending.Push(new Work(Step.Call, Term.A(CBitstr), Count: 5));
                VisitLater(Field(node, 4), path, 4135);
                VisitLater(Field(node, 3), path, 4134);
                VisitLater(Field(node, 2), path, 4133);
                VisitLater(Field(node, 1), path, 4132);
                VisitLater(Field(node, 0), path, 4131);
                break;
            case TupleKind:
                pending.Push(new Work(Step.Call, Term.A(CTuple), Count: 1));
                VisitList(Field(node, 0), path);
                break;
            case LetKind:
                pending.Push(new Work(Step.Call, Term.A(CLet), Count: 3));
                VisitLater(Field(node, 2), path, 4153);
                VisitLater(Field(node, 1), path, 4153);
                VisitList(Field(node, 0), path);
                break;
            case SeqKind:
                pending.Push(new Work(Step.Call, Term.A(CSeq), Count: 2));
                VisitLater(Field(node, 1), path, 4156);
                VisitLater(Field(node, 0), path, 4156);
                break;
            case ApplyKind:
                pending.Push(new Work(Step.Call, Term.A(CApply), Count: 2));
                VisitList(Field(node, 1), path);
                VisitLater(Field(node, 0), path, 4159);
                break;
            case CallKind:
                pending.Push(new Work(Step.Call, Term.A(CCall), Count: 3));
                VisitList(Field(node, 2), path);
                VisitLater(Field(node, 1), path, 4163);
                VisitLater(Field(node, 0), path, 4163);
                break;
            case PrimopKind:
                pending.Push(new Work(Step.Call, Term.A(CPrimop), Count: 2));
                VisitList(Field(node, 1), path);
                VisitLater(Field(node, 0), path, 4167);
                break;
            case CaseKind:
                pending.Push(new Work(Step.Call, Term.A(CCase), Count: 2));
                VisitList(Field(node, 1), path);
                VisitLater(Field(node, 0), path, 4171);
                break;
            case ClauseKind:
                pending.Push(new Work(Step.Call, Term.A(CClause), Count: 3));
                VisitLater(Field(node, 2), path, 4177);
                VisitLater(Field(node, 1), path, 4176);
                VisitList(Field(node, 0), path);
                break;
            case AliasKind:
                pending.Push(new Work(Step.Call, Term.A(CAlias), Count: 2));
                VisitLater(Field(node, 1), path, 4180);
                VisitLater(Field(node, 0), path, 4180);
                break;
            case FunKind:
                pending.Push(new Work(Step.Call, Term.A(CFun), Count: 2));
                VisitLater(Field(node, 1), path, 4184);
                VisitList(Field(node, 0), path);
                break;
            case ReceiveKind:
                pending.Push(new Work(Step.Call, Term.A(CReceive), Count: 3));
                VisitLater(Field(node, 2), path, 4189);
                VisitLater(Field(node, 1), path, 4188);
                VisitList(Field(node, 0), path);
                break;
            case TryKind:
                pending.Push(new Work(Step.Call, Term.A(CTry), Count: 5));
                VisitLater(Field(node, 4), path, 4196);
                VisitList(Field(node, 3), path);
                VisitLater(Field(node, 2), path, 4194);
                VisitList(Field(node, 1), path);
                VisitLater(Field(node, 0), path, 4192);
                break;
            case CatchKind:
                pending.Push(new Work(Step.Call, Term.A(CCatch), Count: 1));
                VisitLater(Field(node, 0), path, 4198);
                break;
            case LetrecKind:
                pending.Push(new Work(Step.Call, Term.A(CLetrec), Count: 2));
                VisitLater(Field(node, 1), path, 4203);
                VisitDefinitions(Field(node, 0), path, 4202);
                break;
            case ModuleKind:
                pending.Push(new Work(Step.Call, Term.A(CModule), Count: 4));
                VisitDefinitions(Field(node, 3), path, 4211);
                VisitDefinitions(Field(node, 2), path, 4209);
                VisitList(Field(node, 1), path);
                VisitLater(Field(node, 0), path, 4206);
                break;
            default:
                using (CerlPath.Enter(context, path))
                    throw CerlCall.Frame(Meta1, 2, 4105).Clause(context, [Term.A(kind), node]);
        }
    }
}
