// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlTreesNames;

namespace Erlang;

// Names are ordsets. Preserve argument order even where two names compare
// numerically equal, since the surviving representative is observable.
internal sealed class CoreTreeVariables(CoreTreeCall call)
{
    private ValueTask<Term> Union(Term left, Term right)
        => call.Call(
            OrdsetCoreNames.Module,
            OrdsetFullNames.Union,
            left,
            right
        );

    private ValueTask<Term> Bind(Term used, Term bound, bool free)
        => call.Call(
            OrdsetCoreNames.Module,
            free ? OrdsetFullNames.Subtract : OrdsetFullNames.Union,
            used,
            bound
        );

    private ValueTask<Term> Add(Term name, Term names)
        => call.Call(
            OrdsetCoreNames.Module,
            OrdsetCoreNames.AddElement,
            name,
            names
        );

    internal async ValueTask<Term> Names(Term node, bool free, int depth = 0)
    {
        await call.Checkpoint(depth);
        string kind = await call.Kind(
            Variables,
            2,
            577,
            node
        );

        ValueTask<Term> Read(string fn) => call.Syntax(fn, node);

        async ValueTask<Term> Child(string fn, int line)
        {
            Term child = await Read(fn);
            using var frame = line == 0 ? null : call.Enter(Variables, 2, line);

            return await Names(child, free, depth + 1);
        }

        async ValueTask<Term> List(string fn, bool tail = false)
        {
            Term list = await Read(fn);
            using var frame = tail ? null : call.Enter(Variables, 2, 702);

            return await InList(list, free, depth);
        }

        switch (kind)
        {
            case LiteralKind or OpaqueKind:
                return Nil.Value;
            case VarKind:
                return Term.List(await Read(C.VarName));
            case ValuesKind:
                return await List(C.ValuesEs, true);
            case ConsKind:
                return await Union(await Child(C.ConsHd, 585), await Child(C.ConsTl, 586));
            case TupleKind:
                return await List(C.TupleEs, true);
            case MapKind:
                return await InList(new Cons(await Read(C.MapArg), await Read(C.MapEs)), free, depth);
            case MapPairKind:
                return await InList(Term.List(await Read(C.MapPairOp), await Read(C.MapPairKey), await Read(C.MapPairVal)), free, depth);
            case RecordKind:
                return await List(C.RecordEs, true);
            case RecordPairKind:
                return await Child(C.RecordPairVal, 0);
            case LetKind:
                Term scope = await Child(C.LetBody, 598);
                Term bound = await BindingNames(await Read(C.LetVars));
                Term visible = await Bind(scope, bound, free);

                return await Union(await Child(C.LetArg, 606), visible);
            case SeqKind:
                return await Union(await Child(C.SeqArg, 608), await Child(C.SeqBody, 609));
            case ApplyKind:
                return await Union(await Child(C.ApplyOp, 612), await List(C.ApplyArgs));
            case CallKind:
                return await Union(await Child(C.CallModule, 615),
                    await Union(await Child(C.CallName, 617), await List(C.CallArgs)));
            case PrimopKind:
                return await List(C.PrimopArgs, true);
            case CaseKind:
                return await Union(await Child(C.CaseArg, 622), await List(C.CaseClauses));
            case ClauseKind:
                Term used = await Union(await Child(C.ClauseGuard, 625), await Child(C.ClauseBody, 626));

                return await Bind(used, await List(C.ClausePats), free);
            case AliasKind:
                Term alias = await call.Read(
                    Variables,
                    2,
                    635,
                    C.VarName,
                    await Read(C.AliasVar)
                );
                Term pattern;
                using (call.Enter(Variables, 2, 559))
                    pattern = await Names(await Read(C.AliasPat), false, depth + 1);

                return await Add(alias, pattern);
            case FunKind:
                return await Bind(await Child(C.FunBody, 638), await BindingNames(await Read(C.FunVars)), free);
            case ReceiveKind:
                return await Union(await List(C.ReceiveClauses),
                    await Union(await Child(C.ReceiveTimeout, 649), await Child(C.ReceiveAction, 650)));
            case TryKind:
                Term body = await Bind(await Child(C.TryBody, 652), await BindingNames(await Read(C.TryVars)), free);
                Term handler = await Bind(await Child(C.TryHandler, 660), await BindingNames(await Read(C.TryEvars)), free);

                return await Union(await Child(C.TryArg, 668), await Union(body, handler));
            case CatchKind:
                return await Child(C.CatchBody, 0);
            case BinaryKind:
                return await List(C.BinarySegments, true);
            case BitstrKind:
                return await Union(await Child(C.BitstrVal, 675), await Child(C.BitstrSize, 676));
            case LetrecKind or ModuleKind:
                bool module = kind == ModuleKind;
                Term definitions;
                using (call.Enter(Variables, 2, 713))
                    definitions = await InList(
                        await Read(module ? C.ModuleDefs : C.LetrecDefs),
                        free,
                        depth,
                        true
                    );
                Term outside = module ? await List(C.ModuleExports) : await Child(C.LetrecBody, 679);
                Term both = await Union(outside, definitions);

                return await Bind(both, await BindingNames(await Read(module ? C.ModuleVars : C.LetrecVars)), free);
            default:
                throw call.Frame(Variables, 2, 577).Case(call.Context, Term.A(kind));
        }
    }

    private async ValueTask<Term> InList(
        Term list,
        bool free,
        int depth,
        bool definitions = false
    )
    {
        string name = definitions ? VarsInDefs : VarsInList;
        int line = definitions ? 715 : 704;
        Term result = Nil.Value;
        while (list is Cons cell)
        {
            Term child = cell.Head;
            if (definitions)
            {
                if (child is not TupleTerm { Items.Count: 2 } pair)
                    break;
                child = pair.Items[1];
            }
            using var frame = call.Enter(name, 3, line + 1);
            result = await Union(await Names(child, free, depth + 1), result);
            list = cell.Tail;
        }
        if (list is not Nil)
            throw call.Clause(
                name,
                line,
                list,
                CoreModules.Boolean(free),
                result
            );

        return result;
    }

    private async ValueTask<Term> BindingNames(Term list)
    {
        using var frame = call.Enter(Variables, 2, 724);
        Term result = Nil.Value;
        while (list is Cons cell)
        {
            Term name = await call.Read(
                VarListNames,
                2,
                727,
                C.VarName,
                cell.Head
            );
            result = await Add(name, result);
            list = cell.Tail;
        }
        if (list is not Nil)
            throw call.Clause(
                VarListNames,
                726,
                list,
                result
            );

        return result;
    }
}
