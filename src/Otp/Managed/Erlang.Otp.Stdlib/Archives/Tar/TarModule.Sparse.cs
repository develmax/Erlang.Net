// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private readonly record struct Extent(BigInteger Offset, BigInteger Length)
    {
        internal BigInteger End => Offset + Length;
    }

    private sealed record SparseMap(List<Extent> Entries, bool Extended);

    private static SparseMap SparseEntries(ReadOnlySpan<byte> block)
    {
        int count = block.Length / SparseLength;
        if (block.Length % SparseLength == 0) throw new ErlangException(N.BadArg);
        var entries = new List<Extent>(count);
        for (int index = count - 1; index >= 0; index--)
        {
            var entry = block.Slice(index * SparseLength, SparseLength);
            if (entry.ContainsAnyExcept((byte)0))
                entries.Add(new Extent(Numeric(entry[..LargeLength]), Numeric(entry[LargeLength..])));
        }
        entries.Reverse();

        return new SparseMap(entries, block[count * SparseLength] == 1);
    }

    private async ValueTask<List<Extent>> ReadSparseMap(SparseMap initial, Reader reader)
    {
        if (!initial.Extended) return initial.Entries;
        var segments = new Stack<List<Extent>>();
        var current = initial;
        while (current.Extended)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            segments.Push(current.Entries);
            var block = await ReadBlock(reader) ?? throw Throw(Failure(Term.A(N.Eof)));
            current = SparseEntries(block.ByteSpan);
        }
        segments.Push(current.Entries);

        // OTP sorts an extended map after appending the blocks in reverse
        // order. Equal offsets must preserve the order of that intermediate list.
        return segments.SelectMany(segment => segment).OrderBy(entry => entry.Offset).ToList();
    }

    private static void ValidateSparse(List<Extent> entries, BigInteger size)
    {
        BigInteger last = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.End > long.MaxValue || entry.End > size)
                throw Throw(Failure(Term.Tuple(Term.A(N.SparseEntry), Term.A(N.OffsetLarge))));
            if (i > 0 && last > entry.Offset)
                throw Throw(Failure(Term.Tuple(Term.A(N.SparseEntry), Term.A(N.Overlap))));
            last = entry.End;
        }
    }
}
