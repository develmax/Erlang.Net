// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using N = Erlang.PrimZipNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip
{
    private static TupleTerm Entry(Term name, Term getInfo, Term getBin)
        => Term.Tuple(
            Term.A(N.Entry),
            name,
            getInfo,
            getBin
        );

    private static TupleTerm Fields(Term entry)
        => entry is TupleTerm { Items: [Atom { Name: N.Entry }, _, _, _] } tuple ? tuple : throw Match(entry);

    private async ValueTask<Term> Fold(FunctionTerm filter, Term initial, TupleTerm archive)
    {
        Term rest = archive.Items[Files];
        Term acc = initial;
        Term output = Nil.Value;
        while (rest is Cons cell)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var row = Fields(cell.Head);
            var decision = await Decide(filter, row, acc);
            output = Include(
                decision.Include,
                row,
                output,
                false
            );
            acc = decision.Next;
            if (!Continue(decision.Continue)) return Success(archive, acc);
            rest = cell.Tail;
        }
        if (rest is not Nil)
            throw Clause(
                N.FoldEntries,
                FoldEntriesLine,
                filter,
                acc,
                rest,
                output,
                archive,
                archive
            );

        return Finish(archive, Reverse(output), acc);
    }

    private static Term Reverse(Term reversed)
    {
        Term result = Nil.Value;
        while (reversed is Cons item)
        {
            result = new Cons(item.Head, result);
            reversed = item.Tail;
        }

        return result;
    }

    private static bool Continue(Term value) => value switch
    {
        Atom { Name: N.True } => true,
        Atom { Name: N.False } => false,
        _ => throw Choice(value)
    };

    private async ValueTask<(Term Continue, Term Include, Term Next)> Decide(FunctionTerm filter, TupleTerm entry, Term acc)
    {
        Term result;
        try
        {
            var file = Term.Tuple(entry.Items[1], entry.Items[2], entry.Items[3]);
            result = await Apply(filter, file, acc);
        }
        catch (ErlangException thrown) when (thrown.ExceptionClass == ErlangExceptionClasses.Throw)
        {
            // Only the filter invocation is covered by the OTP try expression.
            // A throw from an "of" clause is an internal archive error.
            throw Throw(Term.Tuple(Term.A(N.FilterThrow), thrown.Reason));
        }
        if (result is not TupleTerm { Items: [var more, var include, var next] })
            throw Throw(Term.Tuple(Term.A(N.BadFilter), result));

        return (more, include, next);
    }

    private Term Include(
        Term rule,
        Term file,
        Term acc,
        bool opening
    )
    {
        // Preserve left-to-right evaluation of nested inclusion lists, even
        // when an improper tail is reached after a callback changed the result.
        var tails = new Stack<Term>();
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            switch (rule)
            {
                case Atom { Name: N.True }:
                    acc = new Cons(file, acc);
                    break;
                case Atom { Name: N.False } or Nil:
                    break;
                case TupleTerm { Items: [Atom { Name: N.True }, var name] }:
                    var previous = Fields(file);
                    acc = new Cons(Entry(name, previous.Items[2], previous.Items[3]), acc);
                    break;
                case TupleTerm { Items: [Atom { Name: N.True }, var nick, var info, var bin] }:
                    acc = new Cons(Entry(nick, info, bin), acc);
                    break;
                case Cons nested:
                    tails.Push(nested.Tail);
                    rule = nested.Head;
                    continue;
                default:
                    if (opening && tails.Count == 0) throw Choice(rule);
                    throw Throw(Term.Tuple(Term.A(N.BadFilter), rule));
            }
            while (tails.TryPop(out var tail))
            {
                if (tail is Nil) continue;
                if (tail is not Cons)
                {
                    var fold = Functions.Bind(opening && tails.Count == 0 ? N.IncludeNew : N.Include, file);
                    throw Clause(
                        N.FoldOptions,
                        FoldOptionsLine,
                        fold,
                        acc,
                        tail
                    );
                }
                rule = tail;
                break;
            }
            if (rule is not Cons) return acc;
        }
    }
}
