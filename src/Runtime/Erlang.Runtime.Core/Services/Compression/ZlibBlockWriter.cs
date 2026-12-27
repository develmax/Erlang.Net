// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
using System.Buffers.Binary;
using System.Numerics;
using static Erlang.DeflateFormat;
using static Erlang.ZlibCoding;

namespace Erlang;

internal sealed class ZlibBlockWriter(MemoryStream output, int memory)
{
    private static readonly ZlibHuffman FixedLiteralTree = ZlibHuffman.FixedLiterals();
    private static readonly ZlibHuffman FixedDistanceTree = ZlibHuffman.FixedDistances();
    private readonly int limit = (1 << (memory + SymbolCountOffset)) - 1;
    private readonly int[] literals = new int[MaximumLiteralCount];
    private readonly int[] distances = new int[MaximumDistanceSymbol + 1];
    private readonly List<(int Symbol, int Extra, int Value)> codes = [];
    private readonly List<(int Length, int Distance)> tokens = [];
    private int pending;
    private int valid;
    private int extraBits;

    internal bool Full => tokens.Count == limit;
    internal bool Empty => tokens.Count == 0;

    internal void Reset()
    {
        ResetTree();
        pending = 0;
        valid = 0;
    }

    private void ResetTree()
    {
        extraBits = 0;
        tokens.Clear();
        codes.Clear();
        Array.Clear(literals);
        Array.Clear(distances);
    }

    internal void Literal(byte value)
    {
        tokens.Add((value, 0));
        literals[value]++;
    }

    private static int LengthIndex(int length)
    {
        int index = LengthBase.BinarySearch(length);

        return index >= 0 ? index : ~index - 1;
    }

    private static int DistanceIndex(int distance)
    {
        int value = distance - 1;
        if (value < DirectDistanceSymbols) return value;
        int offset = BitOperations.Log2((uint)value) - 1;

        return (offset << 1) + (value >> offset);
    }

    private static int DistanceExtra(int index) => index < DirectDistanceSymbols ? 0 : (index >> 1) - 1;

    internal void Match(int length, int distance)
    {
        tokens.Add((length, distance));
        int lengthIndex = LengthIndex(length);
        int distanceIndex = DistanceIndex(distance);
        literals[FirstLength + lengthIndex]++;
        distances[distanceIndex]++;
        extraBits += LengthExtra[lengthIndex] + DistanceExtra(distanceIndex);
    }

    private void Write(int value, int width)
    {
        pending |= value << valid;
        valid += width;
        while (valid >= ByteBits)
        {
            output.WriteByte((byte)pending);
            pending >>= ByteBits;
            valid -= ByteBits;
        }
    }

    private void Align()
    {
        if (valid != 0) output.WriteByte((byte)pending);
        pending = 0;
        valid = 0;
    }

    private void Send(ZlibHuffman tree, int symbol) => Write(tree.Code(symbol), tree.Lengths[symbol]);

    private void Describe(ZlibHuffman tree)
    {
        int previous = -1;
        int cursor = 0;
        while (cursor < tree.Count)
        {
            int value = tree.Lengths[cursor];
            int maximum = value == 0 ? MaxLongZero : previous == value ? MaxRepeats : MaxRepeats + 1;
            int count = 1;
            while (count < maximum && cursor + count < tree.Count && tree.Lengths[cursor + count] == value)
                count++;
            cursor += count;
            if (value != 0 && value != previous)
            {
                codes.Add((value, 0, 0));
                count--;
            }
            if (count < RepeatThreshold)
            {
                for (int index = 0; index < count; index++) codes.Add((value, 0, 0));
            }
            else if (value != 0)
            {
                codes.Add((RepeatPreviousSymbol, RepeatPreviousBits, count - RepeatPreviousMinimum));
            }
            else if (count <= MaxShortZero)
            {
                codes.Add((RepeatShortZeroSymbol, RepeatShortZeroBits, count - RepeatShortZeroMinimum));
            }
            else
            {
                codes.Add((RepeatLongZeroSymbol, RepeatLongZeroBits, count - RepeatLongZeroMinimum));
            }
            previous = value;
        }
    }

    private static int Cost(ZlibHuffman tree, int[] frequency)
    {
        int total = 0;
        for (int index = 0; index < frequency.Length; index++)
            total += frequency[index] * tree.Lengths[index];

        return total;
    }

    private static int Bytes(int bits) => (bits + BlockHeader + ByteBits - 1) / ByteBits;

    internal void Stored(ReadOnlySpan<byte> bytes, bool last)
    {
        Write(last ? 1 : 0, BlockHeader);
        Align();
        Span<byte> lengths = stackalloc byte[StoredOverhead];
        BinaryPrimitives.WriteUInt16LittleEndian(lengths, (ushort)bytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(lengths[sizeof(ushort)..], (ushort)~bytes.Length);
        output.Write(lengths);
        output.Write(bytes);
    }

    internal void WriteBlock(ReadOnlySpan<byte> bytes, bool canStore, bool last)
    {
        literals[EndBlock]++;
        var literalTree = ZlibHuffman.Build(literals, MaximumCodeBits);
        var distanceTree = ZlibHuffman.Build(distances, MaximumCodeBits);
        Describe(literalTree);
        Describe(distanceTree);
        var stats = new int[CodeLengthSymbols];
        foreach (var item in codes)
        {
            stats[item.Symbol]++;
        }
        var lengthTree = ZlibHuffman.Build(stats, MaxTreeBits);
        int count = CodeLengthSymbols;
        while (count > MinimumCodeLengthCount && lengthTree.Lengths[CodeLengthOrder[count - 1]] == 0)
            count--;
        int size = DynamicLiteralCountBits + DynamicDistanceCountBits + DynamicCodeCountBits + count * CodeLengthBits;
        foreach (var item in codes)
            size += lengthTree.Lengths[item.Symbol] + item.Extra;
        int fixedBytes = Bytes(Cost(FixedLiteralTree, literals) + Cost(FixedDistanceTree, distances) + extraBits);
        int dynamicBytes = Bytes(Cost(literalTree, literals) + Cost(distanceTree, distances) + extraBits + size);
        if (canStore && bytes.Length <= StoredLengthMask && bytes.Length + StoredOverhead <= Math.Min(fixedBytes, dynamicBytes))
        {
            Stored(bytes, last);
            ResetTree();

            return;
        }
        bool useFixed = fixedBytes <= dynamicBytes;
        Write(last ? 1 : 0, FinalFlagBits);
        Write(useFixed ? FixedBlock : DynamicBlock, BlockKindBits);
        if (useFixed)
        {
            literalTree = FixedLiteralTree;
            distanceTree = FixedDistanceTree;
        }
        else
        {
            Write(literalTree.Count - MinimumLiteralCount, DynamicLiteralCountBits);
            Write(distanceTree.Count - MinimumDistanceCount, DynamicDistanceCountBits);
            Write(count - MinimumCodeLengthCount, DynamicCodeCountBits);
            for (int index = 0; index < count; index++)
            {
                Write(lengthTree.Lengths[CodeLengthOrder[index]], CodeLengthBits);
            }
            foreach (var item in codes)
            {
                Send(lengthTree, item.Symbol);
                Write(item.Value, item.Extra);
            }
        }
        foreach (var (length, distance) in tokens)
        {
            if (distance == 0)
            {
                Send(literalTree, length);
                continue;
            }
            int index = LengthIndex(length);
            Send(literalTree, FirstLength + index);
            Write(length - LengthBase[index], LengthExtra[index]);
            int distanceIndex = DistanceIndex(distance);
            Send(distanceTree, distanceIndex);
            int width = DistanceExtra(distanceIndex);
            Write((distance - 1) & ((1 << width) - 1), width);
        }
        Send(literalTree, EndBlock);
        if (last) Align();
        ResetTree();
    }
}
