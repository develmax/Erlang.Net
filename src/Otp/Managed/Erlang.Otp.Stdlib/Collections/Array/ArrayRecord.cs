// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;

namespace Erlang;

// The cached leaf can be newer than the corresponding branch in Elements.
// Publish it only at the same cache boundaries as OTP.
internal readonly record struct ArrayRecord(
    BigInteger Length,
    BigInteger Offset,
    Term Fixed,
    Term Fallback,
    Term Cache,
    BigInteger CacheIndex,
    Term Elements,
    int Bits
)
{
    internal bool IsFixed => Fixed is Atom { Name: ErlangBooleanAtoms.True };

    internal static ArrayRecord Create(BigInteger size, Term fixedFlag, Term fallback)
        => new(
            size,
            BigInteger.Zero,
            fixedFlag,
            fallback,
            ArrayTree.Fill(fallback),
            BigInteger.Zero,
            Nil.Value,
            ArrayTree.FindBits(size - 1)
        );

    internal static ArrayRecord Construct(BigInteger size, Term fallback, Term root)
    {
        int bits = ArrayTree.FindBits(size - 1);

        return new ArrayRecord(
            size,
            0,
            CoreModules.Boolean(false),
            fallback,
            ArrayTree.GetLeaf(
                0,
                bits,
                root,
                fallback
            ),
            0,
            root,
            bits
        );
    }

    internal static bool IsHeader(Term value)
        => value is TupleTerm { Items.Count: RecordFields } tuple && tuple.Items[0] is Atom { Name: Module };

    internal static bool TryRead(Term value, out ArrayRecord array)
    {
        if (value is TupleTerm record && IsHeader(record)
            && record.Items[SizeSlot] is Integer size
            && record.Items[OffsetSlot] is Integer offset
            && record.Items[CacheIndexSlot] is Integer index
            && record.Items[BitsSlot] is Integer bits && bits.Value.Sign >= 0
            && bits.Value <= int.MaxValue - IndexBits && bits.Value % IndexBits == 0)
        {
            array = new ArrayRecord(
                size.Value,
                offset.Value,
                record.Items[FixedSlot],
                record.Items[DefaultSlot],
                record.Items[CacheSlot],
                index.Value,
                record.Items[ElementsSlot],
                (int)bits.Value
            );

            return true;
        }

        array = default;

        return false;
    }

    internal TupleTerm Export() => Term.Tuple(
        Term.A(Module),
        new Integer(Length),
        new Integer(Offset),
        Fixed,
        Fallback,
        Cache,
        new Integer(CacheIndex),
        Elements,
        Term.I(Bits)
    );

    internal Term Flush() => ArrayTree.SetLeaf(
        CacheIndex,
        Bits,
        Elements,
        Cache
    );

    internal bool IsCached(BigInteger index) => index >= CacheIndex && index < CacheIndex + Width;
}
