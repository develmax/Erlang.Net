// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
using static Erlang.DeflateFormat;

namespace Erlang;

// Canonical DEFLATE codes are read most-significant bit first even though
// numeric fields in the same byte stream are packed least-significant first.
internal sealed class ZlibDecodeTable
{
    private readonly int[] first = new int[MaximumCodeBits + 1];
    private readonly int[] counts = new int[MaximumCodeBits + 1];
    private readonly int[] offsets = new int[MaximumCodeBits + 1];
    private readonly int[] symbols;
    internal int Maximum { get; }

    internal ZlibDecodeTable(ReadOnlySpan<int> lengths, bool codeAlphabet = false)
    {
        foreach (int length in lengths)
        {
            if (length == 0) continue;
            if ((uint)length > MaximumCodeBits) throw new InvalidDataException();
            Maximum = Math.Max(Maximum, length);
            counts[length]++;
        }
        int free = 1;
        int used = 0;
        for (int bits = 1; bits <= Maximum; bits++)
        {
            free = (free << 1) - counts[bits];
            if (free < 0) throw new InvalidDataException();
            first[bits] = (first[bits - 1] + counts[bits - 1]) << 1;
            offsets[bits] = used;
            used += counts[bits];
        }
        if (free != 0 && (codeAlphabet || Maximum > 1)) throw new InvalidDataException();
        symbols = new int[used];
        Span<int> next = stackalloc int[MaximumCodeBits + 1];
        offsets.CopyTo(next);
        for (int symbol = 0; symbol < lengths.Length; symbol++)
        {
            int length = lengths[symbol];
            if (length != 0) symbols[next[length]++] = symbol;
        }
    }

    internal bool TryRead(int bits, int code, out int symbol)
    {
        int index = code - first[bits];
        if ((uint)index < (uint)counts[bits])
        {
            symbol = symbols[offsets[bits] + index];

            return true;
        }
        symbol = 0;

        return false;
    }
}
