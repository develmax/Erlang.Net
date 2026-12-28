// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.GbTreeNames;

namespace Erlang;

internal static class GbBalance
{
    internal static int Length(ProcessContext context, Term list, CollectionFrame caller)
    {
        int length = 0;
        Term rest = list;
        while (rest is Cons cell)
        {
            length++;
            rest = cell.Tail;
        }
        if (rest is not Nil)
        {
            using var call = caller.Enter(context);

            throw RuntimeExceptionCapture.Call(
                context,
                new ErlangException(ErlangErrorReasons.BadArgument),
                context.CaptureExecutionChain(),
                ErlangModuleNames.Module,
                ErlangModuleNames.Length,
                [list],
                true
            );
        }

        return length;
    }

    // OTP places the larger half on the left for an ascending list, and on
    // the right when consuming a reversed merge accumulator.
    internal static Term Known(
        Term list,
        int size,
        bool dictionary,
        bool reverse = false
    )
    {
        Term rest = list;

        Term Build(int count)
        {
            if (count == 0)
                return GbNode.End;
            int half = count / 2;
            Term first = Build(half);
            if (rest is not Cons cell || !Read(cell.Head, dictionary, out GbNode node))
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
            rest = cell.Tail;
            Term second = Build(count - half - 1);

            return reverse ? node.Build(second, first) : node.Build(first, second);
        }

        return Build(size);
    }

    private static bool Read(Term entry, bool dictionary, out GbNode node)
    {
        if (!dictionary)
        {
            node = new GbNode(
                entry,
                null,
                GbNode.End,
                GbNode.End
            );

            return true;
        }
        if (entry is TupleTerm { Items.Count: PairArity } pair)
        {
            node = new GbNode(
                pair.Items[0],
                pair.Items[1],
                GbNode.End,
                GbNode.End
            );

            return true;
        }

        node = default;

        return false;
    }

    // The checked constructor tests each adjacent pair at the exact leaf or
    // branch that consumes it. Inconsistent sizes and malformed pairs produce
    // different badmatch and function_clause terms in the two positions.
    internal static Term Checked(
        ProcessContext context,
        Term list,
        BigInteger size,
        bool dictionary,
        GbBalanceFrames frames,
        bool reverse = false
    )
    {
        using var caller = frames.Caller.Enter(context);
        Term rest = list;

        Term Build(long count)
        {
            if (count == 0)
                return GbNode.End;

            long half = count / 2;
            Term left = GbNode.End;
            if (count > 1)
            {
                using var frame = frames.Left.Enter(context);
                left = Build(half);
            }
            if (rest is not Cons cell || !Read(cell.Head, dictionary, out GbNode current))
            {
                if (count == 1)
                    throw frames.Clause.Clause(context, [rest, Term.I(count)]);

                throw frames.Left.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), Term.Tuple(left, rest)));
            }
            rest = cell.Tail;
            if (frames.InvalidOrder is not null && rest is Cons next && Read(next.Head, dictionary, out GbNode second)
                && TermOrder.Compare(current.Key, second.Key) >= 0)
            {
                var frame = count == 1 ? frames.InvalidLeaf! : frames.InvalidBranch!;

                throw frame.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadArgument), Term.A(frames.InvalidOrder)));
            }
            if (count == 1)
                return current.Build(left, GbNode.End);

            using var right = frames.Right.Enter(context);

            Term other = Build(count - half - 1);

            return reverse ? current.Build(other, left) : current.Build(left, other);
        }

        Term root;
        using (frames.List.Enter(context))
        {
            if (size.Sign < 0)
                throw frames.Clause.Clause(context, [list, new Integer(size)]);

            // A corrupt header can claim an arbitrarily large number of nodes.
            // Repeated left descents all have the same source continuation.
            // Skip the identical prefix while the subtree still exceeds any
            // list count accepted by the constructor, then fail at the real leaf.
            int skip = checked((int)Math.Max(0, size.GetBitLength() - (sizeof(int) * 8)));
            root = Build((long)(size >> skip));
        }
        if (dictionary && rest is not Nil)
            throw frames.List.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), Term.Tuple(root, rest)));

        return root;
    }

    internal static Term Rebuild(Term root, int size, bool dictionary)
    {
        var stack = new Stack<GbNode>();
        Term ordered = Nil.Value;
        while (true)
        {
            while (GbNode.TryRead(root, dictionary, out GbNode node))
            {
                stack.Push(node);
                root = node.Right;
            }

            if (!GbNode.IsEnd(root))
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
            if (!stack.TryPop(out GbNode previous))
                break;
            ordered = new Cons(previous.Entry, ordered);
            root = previous.Left;
        }

        return Known(ordered, size, dictionary);
    }
}
