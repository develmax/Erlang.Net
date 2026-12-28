// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;

namespace Erlang;

// The first invocation maps the input type. The second sees numbered
// fields so that check_fun/3 can determine whether key sorting is needed.
internal static class SofsExternal
{
    internal static async ValueTask<(Term Type, bool Sort)> Check(SofsCall call, Term kind, Term function)
    {
        var (nested, initial, bad) = call.Name switch
        {
            Restriction => (1913, 1915, 1925),
            Drestriction => (1999, 2001, 2012),
            Substitution => (2164, 2166, 2171),
            Partition => (2307, 2309, 2320),
            _ => (2816, 2818, 2824)
        };

        if (kind is Cons or Nil)
            throw call.Error(nested);
        Term result = await SofsCallbacks.Invoke(
            call.Context,
            call.At(initial),
            function,
            kind
        );
        try
        {
            if (!Valid(result))
                throw Invalid();

            int counter = 0;

            Term Number(Term value) => value is TupleTerm tuple ? new TupleTerm(tuple.Items.Select(Number)) : Term.I(++counter);

            using var caller = call.At(initial + 1).Enter(call.Context);
            var check = new CollectionFrame(
                Module,
                CheckFunctionHelper,
                3,
                4161
            );
            Term shape = await check.Invoke(call.Context, function, [Number(kind)]);

            return (result, HasHole(shape));
        }
        catch (ErlangException)
        {
            throw call.Error(bad);
        }
    }

    private static bool HasHole(Term shape)
    {
        var pending = new Stack<(Term Value, bool Expand)>();
        pending.Push((shape, true));
        long expected = 1;
        bool gap = false;
        while (pending.TryPop(out var entry))
        {
            if (entry.Expand && entry.Value is TupleTerm tuple)
            {
                for (int i = tuple.Items.Count - 1; i >= 0; i--)
                    pending.Push((tuple.Items[i], true));
            }
            else if (entry.Value is Cons or Nil)
            {
                foreach (Term item in Cons.Items(entry.Value).Reverse())
                    pending.Push((item, false));
            }
            else if (entry.Value is Integer n && n.Value <= expected)
            {
                if (n.Value == expected)
                    expected++;
            }
            else
                gap = true;
        }

        return gap;
    }

    internal static async ValueTask<Term> Map(
        SofsCall call,
        SofsValue source,
        Term function,
        bool sort
    )
    {
        int line = call.Name switch
        {
            Restriction => 1920,
            Drestriction => 2006,
            Substitution => 2169,
            Partition => 2314,
            _ => 2821
        };

        bool invert = call.Name != Substitution;
        var callback = invert ? new CollectionFrame(
            Module,
            RearrangeHelper,
            3,
            4193
        ) : new CollectionFrame(
            Module,
            ExternalSubstituteHelper,
            3,
            3842
        );
        using var outer = call.At(line).Enter(call.Context);
        using var nested = invert ? new CollectionFrame(
            Module,
            InverseSubstitutionHelper,
            3,
            4190
        ).Enter(call.Context) : null;
        var entries = new List<Term>();
        foreach (Term item in source.Items)
        {
            await call.Context.ReduceAsync();
            Term image = await callback.Invoke(call.Context, function, [item]);
            entries.Add(invert ? Term.Tuple(image, item) : Term.Tuple(item, image));
        }
        if (invert && sort)
        {
            entries.Reverse();

            return Cons.From(entries.OrderBy(static item => item));
        }

        return Cons.From(entries);
    }
}
