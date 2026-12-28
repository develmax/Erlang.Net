// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.ArrayNames;

namespace Erlang;

// Construct dense parents bottom-up in groups of sixteen. Only the final
// partial leaf uses the default value. Missing branches are empty lists.
internal sealed class ArrayLeafBuilder(Term fallback)
{
    private List<Term> leaves = [];
    private Term[] current = new Term[Width];
    private int slot;
    private long length;

    internal void Add(Term value)
    {
        current[slot++] = value;
        length++;
        if (slot != Width)
            return;
        leaves.Add(new TupleTerm(current));
        current = new Term[Width];
        slot = 0;
    }

    internal ArrayRecord Complete()
    {
        if (slot > 0 || leaves.Count == 0)
        {
            System.Array.Fill(
                current,
                fallback,
                slot,
                Width - slot
            );
            leaves.Add(new TupleTerm(current));
        }

        while (leaves.Count > 1)
        {
            var parents = new List<Term>();
            for (int i = 0; i < leaves.Count; i += Width)
            {
                int count = Math.Min(Width, leaves.Count - i);
                var branch = new Term[Width];
                leaves.CopyTo(
                    i,
                    branch,
                    0,
                    count
                );
                System.Array.Fill(
                    branch,
                    Nil.Value,
                    count,
                    Width - count
                );
                parents.Add(new TupleTerm(branch));
            }
            leaves = parents;
        }

        return ArrayRecord.Construct(length, fallback, leaves[0]);
    }
}
