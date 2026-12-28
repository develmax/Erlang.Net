// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreesFrames;

namespace Erlang;

internal static class GbTreesMap
{
    // map/2 evaluates the value callback before either subtree. Rebuild
    // without recursive CLR calls, retaining source continuations for guest
    // callbacks even when given a deliberately skewed tree.
    internal static async ValueTask<Term> Transform(ProcessContext context, FunctionTerm callback, Term root)
    {
        using var caller = MapCall.Enter(context);
        var path = new Stack<(GbNode Node, Term Value, Term? Left, IDisposable Scope)>();
        try
        {
            while (true)
            {
                while (GbNode.TryRead(root, true, out GbNode node))
                {
                    await context.ReduceAsync();
                    Term value = await MapCallback.Invoke(context, callback, [node.Key, node.Value!]);
                    path.Push((node, value, null, MapLeft.Enter(context)));
                    root = node.Left;
                }

                if (!GbNode.IsEnd(root))
                    throw MapNode.Clause(context, [callback, root]);

                Term built = GbNode.End;
                while (true)
                {
                    if (!path.TryPop(out var previous))
                        return built;
                    previous.Scope.Dispose();
                    if (previous.Left is null)
                    {
                        path.Push((previous.Node, previous.Value, built, MapRight.Enter(context)));
                        root = previous.Node.Right;
                        break;
                    }
                    built = Term.Tuple(
                        previous.Node.Key,
                        previous.Value,
                        previous.Left,
                        built
                    );
                }
            }
        }
        finally
        {
            while (path.TryPop(out var previous))
                previous.Scope.Dispose();
        }
    }
}
