// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_clauses.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlClausesNames;

namespace Erlang;

// A match is impossible, possible or certain. Both possible and certain
// matches carry the bindings found so far, in reverse discovery order.
internal sealed class CoreClauseMatcher(CoreTreeCall call)
{
    private static Term Result(bool certain, Term bindings) => Term.Tuple(CoreModules.Boolean(certain), bindings);

    internal ValueTask<Term> Many(Term patterns, Term expressions)
    {
        if (expressions is Nil)
            expressions = Placeholders(patterns, false);

        return Pairs(
            patterns,
            expressions,
            Nil.Value,
            0
        );
    }

    internal async ValueTask<Term> One(
        Term pattern,
        Term expression,
        Term bindings,
        int depth
    )
    {
        await call.Checkpoint(depth);
        while (true)
        {
            string kind = await call.Kind(
                Match,
                3,
                293,
                pattern
            );
            switch (kind)
            {
                case VarKind:
                    return Result(true, new Cons(Term.Tuple(pattern, expression), bindings));
                case AliasKind:
                    Term inner = await call.Syntax(C.AliasPat, pattern);
                    Term variable = await call.Syntax(C.AliasVar, pattern);
                    bindings = new Cons(Term.Tuple(variable, expression), bindings);
                    pattern = inner;
                    continue;
                case BinaryKind or MapKind or RecordKind:
                    return await Special(kind, expression, bindings);
                default:
                    return await Data(
                        pattern,
                        expression,
                        bindings,
                        depth
                    );
            }
        }
    }

    private async ValueTask<Term> Special(string kind, Term expression, Term bindings)
    {
        if (expression is Atom { Name: Unknown })
            return Result(false, bindings);

        int line = kind == BinaryKind ? 308 : kind == MapKind ? 333 : 358;
        string other = await call.Kind(
            Match,
            3,
            line,
            expression
        );
        bool impossible = other switch
        {
            ConsKind or TupleKind => true,
            LiteralKind when kind == BinaryKind => await call.Syntax(C.Concrete, expression) is not BitString,
            LiteralKind when kind == MapKind => await call.Syntax(C.Concrete, expression) is not MapTerm,
            LiteralKind => true,
            RecordKind => kind == MapKind,
            MapKind => kind == RecordKind,
            _ => false
        };

        return impossible ? Term.A(Impossible) : Result(false, bindings);
    }

    private async ValueTask<Term> Data(
        Term pattern,
        Term expression,
        Term bindings,
        int depth
    )
    {
        if (await call.Syntax(C.IsData, pattern) is not Atom { Name: ErlangBooleanAtoms.True })
            return Result(false, bindings);
        if (expression is Atom { Name: Unknown }
            || await call.Syntax(C.IsData, expression) is not Atom { Name: ErlangBooleanAtoms.True })
        {
            Term patterns = await call.Syntax(C.DataEs, pattern);
            Term unknowns = Placeholders(patterns, true);
            Term result;
            using (call.Enter(MatchData, 3, 384))
                result = await Pairs(
                    patterns,
                    unknowns,
                    bindings,
                    depth
                );
            if (result is TupleTerm match)
                return Result(false, match.Items[1]);

            return result;
        }

        // OTP computes both arities before comparing the two data shapes.
        Term target = await call.Syntax(C.DataType, expression);
        Term count = await call.Read(
            MatchData,
            3,
            394,
            C.DataArity,
            expression
        );
        Term source = await call.Syntax(C.DataType, pattern);
        Term arity = await call.Read(
            MatchData,
            3,
            395,
            C.DataArity,
            pattern
        );
        if (!target.Equals(source) || !count.Equals(arity))
            return Term.A(Impossible);

        return await Pairs(
            await call.Syntax(C.DataEs, pattern),
            await call.Syntax(C.DataEs, expression),
            bindings,
            depth
        );
    }

    private Term Placeholders(Term items, bool data)
    {
        Term result = Nil.Value;
        while (items is Cons cell)
        {
            result = new Cons(Term.A(Unknown), result);
            items = cell.Tail;
        }
        if (items is not Nil)
        {
            string name = data ? UnknownData : UnknownList;
            int line = data ? 383 : 428;
            using var outer = call.Enter(data ? MatchData : MatchList, data ? 3 : 2, line);
            using var previous = result is Nil ? null : call.Enter(name, 1, line);

            throw call.Frame(name, 1, line).Error(call.Context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), items));
        }

        return result;
    }

    private async ValueTask<Term> Pairs(
        Term patterns,
        Term expressions,
        Term bindings,
        int depth
    )
    {
        IDisposable? uncertain = null;
        try
        {
            while (patterns is Cons left && expressions is Cons right)
            {
                Term match;
                using (call.Enter(MatchList, 3, 433))
                    match = await One(
                        left.Head,
                        right.Head,
                        bindings,
                        depth + 1
                    );
                if (match is not TupleTerm pair)
                    return match;
                bindings = pair.Items[1];
                if (pair.Items[0] is Atom { Name: ErlangBooleanAtoms.False })
                    uncertain ??= call.Enter(MatchList, 3, 438);
                patterns = left.Tail;
                expressions = right.Tail;
            }
            if (patterns is not Nil || expressions is not Nil)
                throw call.Clause(
                    MatchList,
                    432,
                    patterns,
                    expressions,
                    bindings
                );

            return Result(uncertain is null, bindings);
        }
        finally
        {
            uncertain?.Dispose();
        }
    }
}
