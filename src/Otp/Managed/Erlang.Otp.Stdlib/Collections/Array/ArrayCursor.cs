// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;

namespace Erlang;

// One traversal activation. For maps the copied tuple is published only
// after its visited children have returned. Folds never allocate new tuples.
internal sealed class ArrayCursor : IDisposable
{
    private readonly Term original;
    private readonly Term[]? changed;
    private readonly int first;
    private readonly int last;
    private readonly int step;
    private IDisposable? outer;
    private IDisposable? inner;

    internal ArrayCursor(
        Term node,
        BigInteger start,
        int bits,
        BigInteger low,
        BigInteger high,
        bool reverse,
        bool transform,
        Term fallback
    )
    {
        original = node;
        Start = start;
        Bits = bits;
        int lower = (int)((BigInteger.Max(start, low) - start) >> bits);
        int upper = (int)BigInteger.Min(Mask, (high - start) >> bits);
        first = reverse ? upper : lower;
        last = reverse ? lower : upper;
        step = reverse ? -1 : 1;
        Position = first;

        if (!transform)
            return;
        if (node is Nil)
        {
            changed = new Term[Width];
            System.Array.Fill(changed, bits == 0 ? fallback : Nil.Value);
        }
        else
            changed = ArrayTree.Copy(node);
    }

    internal BigInteger Start { get; }
    internal int Bits { get; }
    internal int Position { get; private set; }
    internal bool Empty => original is Nil;
    internal bool Single => first == last;
    internal bool First => Position == first;
    internal bool Last => Position == last;
    internal bool Finished => Position == last + step;

    internal Term Read(Term fallback)
        => Empty ? fallback : ArrayTree.Item(original, Position);

    internal void Advance(Term value)
    {
        if (changed is not null)
        {
            if ((uint)Position >= changed.Length)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            changed[Position] = value;
        }
        Position += step;
    }

    internal Term Finish() => changed is null ? original : new TupleTerm(changed);

    internal void Enter(ProcessContext context, CollectionFrame? caller, CollectionFrame? continuation)
    {
        outer = caller?.Enter(context);
        inner = continuation?.Enter(context);
    }

    public void Dispose()
    {
        inner?.Dispose();
        outer?.Dispose();
    }
}
