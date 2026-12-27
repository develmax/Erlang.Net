// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_clauses.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlClausesNames;

namespace Erlang;

internal static class CerlClausesModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (string name in names)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, args) => Invoke(context, name, args)
                    );
            }

            Add(
                1,
                IsCatchall,
                AnyCatchall,
                EvalGuard,
                Reduce
            );
            Add(
                2,
                Match,
                MatchList,
                Reduce
            );
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, name);
        var call = new CoreTreeCall(context, Module);
        var matcher = new CoreClauseMatcher(call);

        return name switch
        {
            IsCatchall => CoreModules.Boolean(await CatchAll(call, args[0])),
            AnyCatchall => CoreModules.Boolean(await Any(call, args[0])),
            EvalGuard => await Guard(call, args[0]),
            Match => await matcher.One(
                args[0],
                args[1],
                Nil.Value,
                0
            ),
            MatchList => await matcher.Many(args[0], args[1]),
            Reduce => await Select(
                call,
                matcher,
                args[0],
                args.Count == 2 ? args[1] : Nil.Value
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }

    private static async ValueTask<bool> CatchAll(CoreTreeCall call, Term clause)
    {
        using (call.Enter(IsCatchall, 1, 66))
        {
            Term patterns = await call.Syntax(C.ClausePats, clause);
            while (patterns is Cons cell)
            {
                if (await call.Syntax(C.IsCVar, cell.Head) is not Atom { Name: ErlangBooleanAtoms.True })
                    return false;
                patterns = cell.Tail;
            }
            if (patterns is not Nil)
                throw call.Clause(AllVars, 78, patterns);
        }
        using (call.Enter(IsCatchall, 1, 68))
            return await Guard(call, await call.Syntax(C.ClauseGuard, clause)) is TupleTerm
            { Items: [Atom { Name: GuardValue }, Atom { Name: ErlangBooleanAtoms.True }] };
    }

    private static async ValueTask<bool> Any(CoreTreeCall call, Term clauses)
    {
        while (clauses is Cons cell)
        {
            using var current = call.Enter(AnyCatchall, 1, 102);
            if (await CatchAll(call, cell.Head))
                return true;
            clauses = cell.Tail;
        }
        if (clauses is not Nil)
            throw call.Clause(AnyCatchall, 101, clauses);

        return false;
    }

    // Only peel the syntactic wrappers that OTP admits. Never execute an
    // arbitrary Core call or evaluate a branch as part of guard analysis.
    private static async ValueTask<Term> Guard(CoreTreeCall call, Term expression)
    {
        while (true)
        {
            string kind = await call.Kind(
                EvalGuard,
                1,
                128,
                expression
            );
            switch (kind)
            {
                case LiteralKind:
                    return Term.Tuple(Term.A(GuardValue), await call.Syntax(C.Concrete, expression));
                case ValuesKind:
                    if (await call.Syntax(C.ValuesEs, expression) is not Cons { Tail: Nil } single)
                        return Term.A(UnknownGuard);
                    expression = single.Head;
                    break;
                case TryKind:
                    expression = await call.Syntax(C.TryArg, expression);
                    break;
                case SeqKind:
                    expression = await call.Syntax(C.SeqBody, expression);
                    break;
                case LetKind:
                    expression = await call.Syntax(C.LetBody, expression);
                    break;
                case LetrecKind:
                    expression = await call.Syntax(C.LetrecBody, expression);
                    break;
                default:
                    return Term.A(UnknownGuard);
            }
        }
    }

    // Keep possible clauses in their original order. A definite match may
    // eliminate later clauses, but cannot eliminate an earlier possibility.
    private static async ValueTask<Term> Select(
        CoreTreeCall call,
        CoreClauseMatcher matcher,
        Term clauses,
        Term expressions
    )
    {
        Term candidates = Nil.Value;
        while (clauses is Cons cell)
        {
            Term clause = cell.Head;
            clauses = cell.Tail;
            Term patterns = await call.Read(
                Reduce,
                3,
                202,
                C.ClausePats,
                clause
            );
            Term match;
            using (call.Enter(Reduce, 3, 203))
                match = await matcher.Many(patterns, expressions);
            if (match is Atom { Name: Impossible })
                continue;
            if (match is TupleTerm { Items: [Atom { Name: ErlangBooleanAtoms.True }, var bindings] })
            {
                Term guard;
                using (call.Enter(Reduce, 3, 213))
                    guard = await Guard(call, await call.Syntax(C.ClauseGuard, clause));
                if (guard is TupleTerm { Items: [Atom { Name: GuardValue }, Atom { Name: ErlangBooleanAtoms.True }] })
                {
                    if (candidates is Nil)
                        return Term.Tuple(CoreModules.Boolean(true), Term.Tuple(clause, bindings));
                    candidates = new Cons(clause, candidates);
                    clauses = Nil.Value;
                    break;
                }
                if (guard is TupleTerm { Items: [Atom { Name: GuardValue }, Atom { Name: ErlangBooleanAtoms.False }] })
                    continue;
            }

            candidates = new Cons(clause, candidates);
        }
        if (clauses is not Nil)
            throw call.Clause(
                Reduce,
                201,
                clauses,
                expressions,
                candidates
            );
        Term result = await call.Call(ListModuleNames.Module, ListModuleNames.Reverse, candidates);

        return Term.Tuple(CoreModules.Boolean(false), result);
    }
}
