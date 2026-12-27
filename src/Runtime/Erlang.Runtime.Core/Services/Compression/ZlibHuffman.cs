// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
using static Erlang.DeflateFormat;

namespace Erlang;

// Reproduce zlib's frequency and depth ordering, including ties. An ordinary
// priority queue would generate different encodings for equal frequencies.
internal sealed class ZlibHuffman
{
    private readonly int[] codes;
    internal int[] Lengths { get; }
    internal int Count { get; }

    internal int Code(int symbol) => codes[symbol];

    private ZlibHuffman(int[] lengths, int used)
    {
        Lengths = lengths;
        Count = used;
        codes = new int[used];
        Span<int> counts = stackalloc int[MaximumCodeBits + 1];
        Span<int> next = stackalloc int[MaximumCodeBits + 1];
        counts.Clear();
        next.Clear();
        for (int symbol = 0; symbol < used; symbol++)
        {
            if (lengths[symbol] != 0) counts[lengths[symbol]]++;
        }
        for (int bits = 1; bits <= MaximumCodeBits; bits++)
        {
            next[bits] = (next[bits - 1] + counts[bits - 1]) << 1;
        }
        for (int symbol = 0; symbol < used; symbol++)
        {
            int width = lengths[symbol];
            if (width == 0) continue;
            int value = next[width]++;
            int reverse = 0;
            for (int k = 0; k < width; k++)
            {
                reverse = (reverse << 1) | (value & 1);
                value >>= 1;
            }
            codes[symbol] = reverse;
        }
    }

    internal static ZlibHuffman FixedLiterals()
    {
        var lengths = new int[FixedLiteralSymbols];
        Array.Fill(
            lengths,
            FixedLowBits,
            0,
            FixedLowSymbols
        );
        Array.Fill(
            lengths,
            FixedHighBits,
            FixedLowSymbols,
            FixedHighSymbols
        );
        Array.Fill(
            lengths,
            FixedLengthBits,
            EndBlock,
            FixedLengthSymbols
        );
        Array.Fill(
            lengths,
            FixedLastBits,
            FixedLastSymbol,
            FixedLastSymbols
        );

        return new ZlibHuffman(lengths, lengths.Length);
    }

    internal static ZlibHuffman FixedDistances()
    {
        var lengths = new int[FixedDistanceSymbols];
        Array.Fill(lengths, FixedDistanceBits);

        return new ZlibHuffman(lengths, lengths.Length);
    }

    internal static ZlibHuffman Build(int[] histogram, int maxBits)
    {
        int capacity = histogram.Length * 2 + 1;
        var queue = new int[capacity];
        var frequency = new int[capacity];
        histogram.CopyTo(frequency, 0);
        var depth = new int[capacity];
        var parent = new int[capacity];
        int count = 0;
        int highest = -1;
        for (int i = 0; i < histogram.Length; i++)
        {
            if (frequency[i] == 0) continue;
            queue[++count] = i;
            highest = i;
        }
        while (count < 2)
        {
            int filler = highest < 2 ? ++highest : 0;
            queue[++count] = filler;
            frequency[filler] = 1;
        }

        bool Earlier(int first, int second) => frequency[first] < frequency[second]
            || frequency[first] == frequency[second] && depth[first] <= depth[second];

        void Sink(int index)
        {
            int current = queue[index];
            while (index * 2 <= count)
            {
                int child = index * 2;
                if (child < count && Earlier(queue[child + 1], queue[child])) child++;
                if (Earlier(current, queue[child])) break;
                queue[index] = queue[child];
                index = child;
            }
            queue[index] = current;
        }

        for (int k = count / 2; k != 0; k--) Sink(k);
        int cursor = capacity;
        int node = histogram.Length;
        while (count > 1)
        {
            int first = queue[1];
            queue[1] = queue[count--];
            Sink(1);
            int second = queue[1];
            queue[--cursor] = first;
            queue[--cursor] = second;
            frequency[node] = frequency[first] + frequency[second];
            depth[node] = Math.Max(depth[first], depth[second]) + 1;
            parent[first] = node;
            parent[second] = node;
            queue[1] = node++;
            Sink(1);
        }

        var lengths = new int[capacity];
        var perLength = new int[maxBits + 1];
        int excess = 0;
        for (int index = cursor; index < capacity; index++)
        {
            int symbol = queue[index];
            int length = lengths[parent[symbol]] + 1;
            if (length > maxBits)
            {
                length = maxBits;
                excess++;
            }
            lengths[symbol] = length;
            if (symbol <= highest) perLength[length]++;
        }
        if (excess > 0)
        {
            // Move one leaf down a level and remove a longest leaf until
            // the permitted maximum code length fits the complete tree.
            do
            {
                int bits = maxBits - 1;
                while (perLength[bits] == 0) bits--;
                perLength[bits]--;
                perLength[bits + 1] += 2;
                perLength[maxBits]--;
                excess -= 2;
            }
            while (excess > 0);
            int index = capacity;
            for (int bits = maxBits; bits > 0; bits--)
            {
                int slots = perLength[bits];
                while (slots != 0)
                {
                    int symbol = queue[--index];
                    if (symbol > highest) continue;
                    lengths[symbol] = bits;
                    slots--;
                }
            }
        }

        return new ZlibHuffman(lengths, highest + 1);
    }
}
