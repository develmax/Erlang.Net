// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreeNames;

namespace Erlang;

// A missing CLR value denotes a set node. The Erlang atom nil and the empty
// list are both regular user values in a four-element dictionary node.
internal readonly record struct GbNode(
    Term Key,
    Term? Value,
    Term Left,
    Term Right
)
{
    internal static Atom End => Term.A(Leaf);
    internal static TupleTerm EmptyTree => Term.Tuple(Term.I(0), End);
    internal Term Entry => Value is null ? Key : Term.Tuple(Key, Value);

    internal TupleTerm Build(Term left, Term right)
        => Value is null ? Term.Tuple(Key, left, right) : Term.Tuple(
            Key,
            Value,
            left,
            right
        );

    internal TupleTerm Replace(bool left, Term child)
        => left ? Build(child, Right) : Build(Left, child);

    internal static bool IsEnd(Term value) => value is Atom { Name: Leaf };

    internal static bool TryRead(Term root, bool dictionary, out GbNode node)
    {
        if (root is TupleTerm tuple && tuple.Items.Count == (dictionary ? TreeNodeArity : SetNodeArity))
        {
            node = new GbNode(
                tuple.Items[0],
                dictionary ? tuple.Items[1] : null,
                tuple.Items[^2],
                tuple.Items[^1]
            );

            return true;
        }

        node = default;

        return false;
    }

    internal static bool IsEmptyTree(Term value)
        => value is TupleTerm { Items.Count: HeaderArity } tree
            && tree.Items[0].Equals(Term.I(0)) && IsEnd(tree.Items[1]);

    internal static bool Nonnegative(Term value) => value is Integer size && size.Value.Sign >= 0;
}
