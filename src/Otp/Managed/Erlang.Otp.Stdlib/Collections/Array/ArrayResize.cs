// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;
using static Erlang.ArrayTree;

namespace Erlang;

internal static class ArrayResize
{
    internal static ArrayRecord Shift(ArrayRecord array, BigInteger steps)
    {
        if (steps.IsZero)
            return array;
        BigInteger offset = array.Offset + steps;
        BigInteger length = array.Length - steps;
        if (offset.Sign < 0)
            return GrowLeft(array, offset, length);

        ArrayRecord shifted = array with { Length = length, Offset = offset };

        return array.CacheIndex >= length ? MoveCache(shifted, Block(offset)) : shifted;
    }

    internal static ArrayRecord Slice(ArrayRecord array, BigInteger start, BigInteger length)
    {
        var shifted = Shift(array, start);
        if (shifted.CacheIndex > shifted.Offset + length)
            shifted = MoveCache(shifted, Block(start));

        return shifted with { Length = length };
    }

    private static ArrayRecord MoveCache(ArrayRecord array, BigInteger index)
    {
        Term root = array.Flush();

        return array with
        {
            Elements = root,
            CacheIndex = index,
            Cache = GetLeaf(
                index,
                array.Bits,
                root,
                array.Fallback
            )
        };
    }

    internal static ArrayRecord Resize(ArrayRecord array, BigInteger size)
    {
        if (size == array.Length && array.Offset.IsZero && size >= (BigInteger.One << array.Bits))
            return array;

        // A larger visible range must not expose values hidden by an older shift
        // or slice. First prune the previous logical bounds and then grow.
        var (root, offset, bits) = Shrink(array, BigInteger.Min(size, array.Length));
        if (size > array.Length)
            (root, bits) = Grow(offset + size - 1, root, bits);

        return array with
        {
            Length = size,
            Offset = offset,
            Elements = root,
            Bits = bits,
            CacheIndex = BigInteger.Zero,
            Cache = GetLeaf(
                0,
                bits,
                root,
                array.Fallback
            )
        };
    }

    private static (Term Root, BigInteger Offset, int Bits) Shrink(ArrayRecord array, BigInteger size)
    {
        BigInteger offset = array.Offset;
        if (offset.IsZero && size.IsZero)
            return (Nil.Value, 0, 0);
        int bits = array.Bits;
        Term root = array.Flush();
        BigInteger last = size - 1;
        if (offset.Sign > 0)
        {
            while (root is not Nil && bits > 0 && (offset >> bits) == ((offset + last) >> bits))
            {
                root = Item(root, (int)(offset >> bits));
                offset &= (BigInteger.One << bits) - 1;
                bits -= IndexBits;
            }
            if (root is Nil)
                return (Nil.Value, 0, FindBits(last));
            root = Prune(
                root,
                bits,
                offset,
                array.Fallback,
                true
            );
        }
        BigInteger end = offset + last;
        while (root is not Nil && bits > 0 && end < (BigInteger.One << bits))
        {
            root = Item(root, 0);
            bits -= IndexBits;
        }
        if (root is Nil)
            return (Nil.Value, offset, FindBits(end));

        return (Prune(
            root,
            bits,
            end,
            array.Fallback,
            false
        ), offset, bits);
    }

    private static Term Prune(
        Term root,
        int bits,
        BigInteger index,
        Term fallback,
        bool left
    )
    {
        var path = new Stack<(Term[] Elements, int Slot)>();
        while (root is not Nil)
        {
            int slot = (int)(index >> bits);
            Term[] children = Copy(root);
            Term empty = bits == 0 ? fallback : Nil.Value;
            for (int i = 0; i < children.Length; i++)
            {
                if (left ? i < slot : i > slot)
                    children[i] = empty;
            }
            if (bits == 0)
            {
                root = new TupleTerm(children);
                break;
            }

            path.Push((children, slot));
            index &= (BigInteger.One << bits) - 1;
            bits -= IndexBits;
            root = Item(root, slot);
        }
        while (path.TryPop(out var parent))
        {
            parent.Elements[parent.Slot] = root;
            root = new TupleTerm(parent.Elements);
        }

        return root;
    }
}
