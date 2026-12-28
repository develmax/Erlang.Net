// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlTreesNames;

namespace Erlang;

// next_free/2 has a different scope from variables/2. In particular, it
// visits record arguments and keys, and only definitions in a module.
internal sealed class CoreTreeNextFree(CoreTreeCall call)
{
    private Integer maximum = Term.I(-1);

    internal async ValueTask<Term> Next(Term node)
    {
        using var frame = call.Enter(NextFreeVariableName, 1, 745);
        await Visit(node, 0);

        return new Integer(maximum.Value + 1);
    }

    private async ValueTask Visit(Term node, int depth)
    {
        await call.Checkpoint(depth);
        string kind = await call.Kind(
            NextFree,
            2,
            748,
            node
        );

        ValueTask<Term> Read(string getter) => call.Syntax(getter, node);

        async ValueTask Child(string getter, int line = 0)
        {
            Term child = await Read(getter);
            using var frame = line == 0 ? null : call.Enter(NextFree, 2, line);
            await Visit(child, depth + 1);
        }

        async ValueTask List(string getter, int line = 0, bool definitions = false)
        {
            using var frame = line == 0 ? null : call.Enter(NextFree, 2, line);
            await VisitList(await Read(getter), depth, definitions);
        }

        switch (kind)
        {
            case LiteralKind or OpaqueKind:
                break;
            case VarKind:
                if (await Read(C.VarName) is Integer number && number.Value > maximum.Value)
                    maximum = number;
                break;
            case ValuesKind:
                await List(C.ValuesEs);
                break;
            case ConsKind:
                await Child(C.ConsTl, 761);
                await Child(C.ConsHd);
                break;
            case TupleKind:
                await List(C.TupleEs);
                break;
            case MapKind:
                await VisitList(new Cons(await Read(C.MapArg), await Read(C.MapEs)), depth);
                break;
            case MapPairKind:
                await VisitList(Term.List(await Read(C.MapPairOp), await Read(C.MapPairKey), await Read(C.MapPairVal)), depth);
                break;
            case RecordKind:
                await VisitList(new Cons(await Read(C.RecordArg), await Read(C.RecordEs)), depth);
                break;
            case RecordPairKind:
                await VisitList(Term.List(await Read(C.RecordPairKey), await Read(C.RecordPairVal)), depth);
                break;
            case LetKind:
                await Child(C.LetBody, 775);
                await List(C.LetVars, 776);
                await Child(C.LetArg);
                break;
            case SeqKind:
                await Child(C.SeqBody, 780);
                await Child(C.SeqArg);
                break;
            case ApplyKind:
                await List(C.ApplyArgs, 783);
                await Child(C.ApplyOp);
                break;
            case CallKind:
                await List(C.CallArgs, 787);
                await Child(C.CallName, 786);
                await Child(C.CallModule);
                break;
            case PrimopKind:
                await List(C.PrimopArgs);
                break;
            case CaseKind:
                await List(C.CaseClauses, 793);
                await Child(C.CaseArg);
                break;
            case ClauseKind:
                await Child(C.ClauseBody, 796);
                await Child(C.ClauseGuard, 795);
                await List(C.ClausePats);
                break;
            case AliasKind:
                await Child(C.AliasPat, 800);
                await Child(C.AliasVar);
                break;
            case FunKind:
                await List(C.FunVars, 803);
                await Child(C.FunBody);
                break;
            case ReceiveKind:
                await Child(C.ReceiveTimeout, 806);
                await List(C.ReceiveClauses, 805);
                await Child(C.ReceiveAction);
                break;
            case TryKind:
                await Child(C.TryBody, 809);
                await List(C.TryVars, 810);
                await Child(C.TryHandler, 811);
                await List(C.TryEvars, 812);
                await Child(C.TryArg);
                break;
            case CatchKind:
                await Child(C.CatchBody);
                break;
            case BinaryKind:
                await List(C.BinarySegments);
                break;
            case BitstrKind:
                await Child(C.BitstrSize, 819);
                await Child(C.BitstrVal);
                break;
            case LetrecKind:
                await List(C.LetrecDefs, 821, true);
                await Child(C.LetrecBody, 822);
                await List(C.LetrecVars);
                break;
            case ModuleKind:
                await List(C.ModuleDefs, definitions: true);
                break;
            default:
                throw call.Frame(NextFree, 2, 748).Case(call.Context, Term.A(kind));
        }
    }

    private async ValueTask VisitList(Term list, int depth, bool definitions = false)
    {
        string name = definitions ? NextFreeInDefs : NextFreeInList;
        int line = definitions ? 835 : 830;
        while (list is Cons cell)
        {
            Term child = cell.Head;
            if (definitions)
            {
                if (child is not TupleTerm { Items.Count: 2 } pair)
                    break;
                child = pair.Items[1];
            }
            using var frame = call.Enter(name, 2, line + 1);
            await Visit(child, depth + 1);
            list = cell.Tail;
        }
        if (list is not Nil)
            throw call.Clause(
                name,
                line,
                list,
                maximum
            );
    }
}
