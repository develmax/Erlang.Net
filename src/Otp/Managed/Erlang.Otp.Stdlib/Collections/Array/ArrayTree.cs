// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;

namespace Erlang;

internal static class ArrayTree
{
    internal static int FindBits(BigInteger index)
    {
        if (index < Width)
            return 0;

        return checked((int)((index.GetBitLength() - 1) / IndexBits * IndexBits));
    }

    internal static BigInteger Block(BigInteger index) => index & ~Mask;

    internal static int Slot(BigInteger index, int bits) => (int)((index >> bits) & Mask);

    internal static TupleTerm Fill(Term value) => new(Enumerable.Repeat(value, Width));

    internal static Term[] Copy(Term node)
    {
        if (node is not TupleTerm tuple)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return tuple.Items.ToArray();
    }

    internal static Term Item(Term node, int slot)
    {
        if (node is not TupleTerm tuple || (uint)slot >= tuple.Items.Count)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return tuple.Items[slot];
    }

    internal static TupleTerm Replace(Term node, int slot, Term value)
    {
        var elements = Copy(node);
        if ((uint)slot >= elements.Length)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        elements[slot] = value;

        return new TupleTerm(elements);
    }

    private static TupleTerm Parent(int slot, Term value)
    {
        Term[] children = new Term[Width];
        System.Array.Fill(children, Nil.Value);
        children[slot] = value;

        return new TupleTerm(children);
    }

    internal static Term GetLeaf(
        BigInteger index,
        int bits,
        Term root,
        Term fallback
    )
    {
        while (bits > 0 && root is not Nil)
        {
            root = Item(root, Slot(index, bits));
            bits -= IndexBits;
        }

        return root is Nil ? Fill(fallback) : root;
    }

    internal static Term SetLeaf(
        BigInteger index,
        int bits,
        Term root,
        Term cache
    )
    {
        if (bits == 0)
            return cache;
        var path = new Stack<(Term Node, int Slot)>();
        while (bits > 0 && root is not Nil)
        {
            int slot = Slot(index, bits);
            path.Push((root, slot));
            root = Item(root, slot);
            bits -= IndexBits;
        }
        for (int level = IndexBits; level <= bits; level += IndexBits)
            cache = Parent(Slot(index, level), cache);
        while (path.TryPop(out var item))
            cache = Replace(item.Node, item.Slot, cache);

        return cache;
    }

    internal static (Term Root, int Bits) Grow(BigInteger index, Term root, int bits)
    {
        int needed = Math.Max(bits, FindBits(index));
        if (root is not Nil)
        {
            for (int level = bits; level < needed; level += IndexBits)
                root = Parent(0, root);
        }

        return (root, needed);
    }

    // Place the old root in the middle of each new level. Its cache retains
    // the same contents and moves by the same amount as the origin.
    internal static ArrayRecord GrowLeft(ArrayRecord array, BigInteger offset, BigInteger length)
    {
        BigInteger current = offset;
        Term root = array.Elements;
        int bits = array.Bits;
        while (current.Sign < 0)
        {
            bits = checked(bits + IndexBits);
            current += (BigInteger)LeftGrowthSlot << bits;
            if (root is not Nil)
                root = Parent(LeftGrowthSlot, root);
        }

        return array with
        {
            Offset = current,
            Length = length,
            CacheIndex = array.CacheIndex + current - offset,
            Elements = root,
            Bits = bits
        };
    }

    internal static Term Get(ArrayRecord array, BigInteger logical)
    {
        BigInteger index = logical + array.Offset;
        if (array.IsCached(index))
            return Item(array.Cache, (int)(index - array.CacheIndex));
        int bits = array.Bits;
        Term root = array.Elements;
        while (bits > 0 && root is not Nil)
        {
            root = Item(root, Slot(index, bits));
            bits -= IndexBits;
        }

        return root is Nil ? array.Fallback : Item(root, Slot(index, 0));
    }

    internal static ArrayRecord Put(ArrayRecord array, BigInteger logical, Term value)
    {
        BigInteger index = logical + array.Offset;
        BigInteger length = BigInteger.Max(logical + 1, array.Length);
        if (array.IsCached(index))
            return array with { Length = length, Cache = Replace(array.Cache, (int)(index - array.CacheIndex), value) };

        BigInteger cacheIndex = Block(index);
        var (root, bits) = Grow(index, array.Elements, array.Bits);
        root = SetLeaf(
            array.CacheIndex,
            bits,
            root,
            array.Cache
        );
        Term cache = GetLeaf(
            cacheIndex,
            bits,
            root,
            array.Fallback
        );

        return array with
        {
            Length = length,
            Elements = root,
            Bits = bits,
            CacheIndex = cacheIndex,
            Cache = Replace(cache, Slot(index, 0), value)
        };
    }

    internal static ArrayRecord Reset(ArrayRecord array, BigInteger logical)
    {
        BigInteger index = logical + array.Offset;
        if (array.IsCached(index))
            return array with { Cache = Replace(array.Cache, (int)(index - array.CacheIndex), array.Fallback) };

        // reset_1 leaves holes unexpanded and does not exchange cached leaves.
        if (Get(array, logical).Equals(array.Fallback))
            return array;
        Term leaf = GetLeaf(
            index,
            array.Bits,
            array.Elements,
            array.Fallback
        );
        leaf = Replace(leaf, Slot(index, 0), array.Fallback);

        return array with
        {
            Elements = SetLeaf(
                index,
                array.Bits,
                array.Elements,
                leaf
            )
        };
    }
}
