// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;
using static Erlang.ArrayFrames;
using static Erlang.ArrayTree;

namespace Erlang;

internal static class ArrayBuild
{
    internal static ArrayRecord NewArray(ProcessContext context, IReadOnlyList<Term> args)
    {
        BigInteger size = 0;
        bool fixedSize = args.Count == 2;
        if (fixedSize)
        {
            if (args[0] is not Integer length || length.Value.Sign < 0)
                throw Bad(context, NewSizeError);
            size = length.Value;
        }

        Term fallback = Term.A(DefaultValue);
        Term options = args.Count == 0 ? Nil.Value : args[^1];
        if (options is not (Cons or Nil))
            options = Term.List(options);
        while (options is Cons cell)
        {
            Term item = cell.Head;
            options = cell.Tail;
            if (item is Atom { Name: FixedOption })
            {
                fixedSize = true;
                continue;
            }

            if (item is TupleTerm { Items.Count: 2 } pair && pair.Items[0] is Atom name)
            {
                switch (name.Name)
                {
                    case FixedOption when pair.Items[1] is Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } flag:
                        fixedSize = flag.Name == ErlangBooleanAtoms.True;
                        continue;
                    case Default:
                        fallback = pair.Items[1];
                        continue;
                    case Size:
                        item = pair.Items[1];
                        break;
                }
            }
            if (item is not Integer count || count.Value.Sign < 0)
                throw Bad(context, OptionError);
            size = count.Value;
            fixedSize = true;
        }
        if (options is not Nil)
            throw Bad(context, OptionError);

        return ArrayRecord.Create(size, CoreModules.Boolean(fixedSize), fallback);
    }

    internal static async ValueTask<ArrayRecord> FromSequence(ProcessContext context, Term list, Term fallback)
    {
        if (list is Nil)
            return ArrayRecord.Create(0, CoreModules.Boolean(false), fallback);
        if (list is not Cons)
            throw Bad(context, ListError);

        var builder = new ArrayLeafBuilder(fallback);
        while (list is Cons cell)
        {
            await context.ReduceAsync();
            builder.Add(cell.Head);
            list = cell.Tail;
        }
        if (list is not Nil)
        {
            using var caller = ListCall.Enter(context);

            throw Bad(context, ListTailError);
        }

        return builder.Complete();
    }

    internal static async ValueTask<ArrayRecord> Generate(
        ProcessContext context,
        Term function,
        Term state,
        Term fallback
    )
    {
        if (function is not FunctionTerm { Arity: 1 } callback)
            throw Bad(context, FromError);
        Term step = await InitialCall.Invoke(context, callback, [state]);
        using var caller = FromCall.Enter(context);
        var builder = new ArrayLeafBuilder(fallback);
        while (step is TupleTerm { Items.Count: 2 } pair)
        {
            await context.ReduceAsync();
            builder.Add(pair.Items[0]);
            step = await NextCall.Invoke(context, callback, [pair.Items[1]]);
        }
        if (step is not Atom { Name: Done })
            throw Bad(context, GeneratorError);

        // An immediately finished generator still materializes a full leaf.
        return builder.Complete();
    }

    internal static async ValueTask<ArrayRecord> FromPairs(ProcessContext context, Term list, Term fallback)
    {
        if (list is Nil)
            return ArrayRecord.Create(0, CoreModules.Boolean(false), fallback);
        if (list is not Cons)
            throw Bad(context, PairsError);

        using var caller = PairsCall.Enter(context);
        BigInteger index = 0;
        Term root = Nil.Value;
        int bits = 0;
        while (list is not Nil)
        {
            await context.ReduceAsync();
            if (list is not Cons { Head: TupleTerm { Items.Count: 2 } first })
                throw PairShape.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadArgument), list));

            // The strict comparison matters. An index at exactly the next
            // boundary leaves a materialized default leaf to its left.
            if (first.Items[0] is Integer next && next.Value > index + Width)
                index = Block(next.Value);
            BigInteger start = index;
            Term[] items = new Term[Width];
            System.Array.Fill(items, fallback);
            for (int slot = 0; slot < Width && list is Cons cell; slot++)
            {
                if (cell.Head is not TupleTerm { Items.Count: 2 } pair || pair.Items[0] is not Integer key || key.Value < index)
                {
                    using var pending = PairCall.Enter(context);

                    throw PairOrder.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadArgument), list));
                }
                if (key.Value == index)
                {
                    items[slot] = pair.Items[1];
                    list = cell.Tail;
                }
                index++;
            }
            (root, bits) = Grow(start, root, bits);
            root = SetLeaf(
                start,
                bits,
                root,
                new TupleTerm(items)
            );
        }

        return ArrayRecord.Construct(index, fallback, root);
    }
}
