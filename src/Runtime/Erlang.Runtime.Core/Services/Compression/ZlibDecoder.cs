// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
using static Erlang.DeflateFormat;
using static Erlang.ZlibCoding;
using Stage = Erlang.ZlibDecodePhase;

namespace Erlang;

// A bounded streaming inflater. Every phase can suspend between bytes. It
// consumes only its own member, retaining any following frame in ZlibInput.
internal sealed class ZlibDecoder(ZlibInput input)
{
    private static readonly ZlibDecodeTable FixedLiterals = new(ZlibHuffman.FixedLiterals().Lengths);
    private static readonly ZlibDecodeTable FixedDistances = new(ZlibHuffman.FixedDistances().Lengths);
    private ZlibDecodeTable literals = FixedLiterals;
    private ZlibDecodeTable distances = FixedDistances;
    private ZlibDecodeTable? alphabet;
    private Stage stage;
    private ulong pending;
    private int valid;
    private int prefix;
    private int prefixLength;
    private bool final;
    private int literalCount;
    private int distanceCount;
    private int codeCount;
    private int[] lengths = [];
    private int at;
    private int symbol;
    private int bytes;
    private int distance;

    private int Read(int width)
    {
        while (valid < width)
        {
            ulong value = input.Take();
            pending |= value << valid;
            valid += ByteBits;
        }
        int result = (int)(pending & ((1UL << width) - 1));
        pending >>= width;
        valid -= width;

        return result;
    }

    private int Decode(ZlibDecodeTable table)
    {
        while (prefixLength < table.Maximum)
        {
            prefix = (prefix << 1) | Read(1);
            if (table.TryRead(++prefixLength, prefix, out int value))
            {
                prefixLength = 0;
                prefix = 0;

                return value;
            }
        }
        throw new InvalidDataException();
    }

    private void StartBlock()
    {
        int header = Read(BlockHeader);
        final = (header & 1) != 0;
        switch (header >> FinalFlagBits)
        {
            case StoredBlock:
                DropPadding();
                stage = Stage.StoredLength;
                break;
            case FixedBlock:
                literals = FixedLiterals;
                distances = FixedDistances;
                stage = Stage.Symbol;
                break;
            case DynamicBlock:
                stage = Stage.DynamicCounts;
                break;
            default:
                throw new InvalidDataException();
        }
    }

    private void DropPadding()
    {
        pending = 0;
        valid = 0;
    }

    private void EndBlockData()
    {
        if (final) DropPadding();
        stage = final ? Stage.End : Stage.Block;
    }

    private void DynamicCounts()
    {
        int counts = Read(DynamicLiteralCountBits + DynamicDistanceCountBits + DynamicCodeCountBits);
        literalCount = MinimumLiteralCount + (counts & ((1 << DynamicLiteralCountBits) - 1));
        counts >>= DynamicLiteralCountBits;
        distanceCount = MinimumDistanceCount + (counts & ((1 << DynamicDistanceCountBits) - 1));
        codeCount = MinimumCodeLengthCount + (counts >> DynamicDistanceCountBits);
        if (literalCount > MaximumLiteralCount || distanceCount > MaximumDistanceSymbol + 1)
            throw new InvalidDataException();
        lengths = new int[CodeLengthSymbols];
        at = 0;
        stage = Stage.CodeLengths;
    }

    private void ReadCodeLengths()
    {
        while (at < codeCount)
        {
            lengths[CodeLengthOrder[at]] = Read(CodeLengthBits);
            at++;
        }
        alphabet = new ZlibDecodeTable(lengths, true);
        lengths = new int[literalCount + distanceCount];
        at = 0;
        stage = Stage.Alphabet;
    }

    private void ReadAlphabet()
    {
        while (at < lengths.Length)
        {
            symbol = Decode(alphabet!);
            if (symbol >= RepeatPreviousSymbol)
            {
                stage = Stage.RepeatedLength;

                return;
            }
            lengths[at++] = symbol;
        }
        if (lengths[EndBlock] == 0) throw new InvalidDataException();
        literals = new ZlibDecodeTable(lengths.AsSpan(0, literalCount));
        distances = new ZlibDecodeTable(lengths.AsSpan(literalCount));
        stage = Stage.Symbol;
    }

    private void RepeatLength()
    {
        int value = 0;
        int count;
        switch (symbol)
        {
            case RepeatPreviousSymbol:
                if (at == 0) throw new InvalidDataException();
                value = lengths[at - 1];
                count = RepeatPreviousMinimum + Read(RepeatPreviousBits);
                break;
            case RepeatShortZeroSymbol:
                count = RepeatShortZeroMinimum + Read(RepeatShortZeroBits);
                break;
            default:
                count = RepeatLongZeroMinimum + Read(RepeatLongZeroBits);
                break;
        }
        if (count > lengths.Length - at) throw new InvalidDataException();
        Array.Fill(
            lengths,
            value,
            at,
            count
        );
        at += count;
        stage = Stage.Alphabet;
    }

    internal bool Expand(ZlibHistory history, Span<byte> output, ref int count)
    {
        while (true)
        {
            switch (stage)
            {
                case Stage.Block:
                    StartBlock();
                    break;
                case Stage.StoredLength:
                    int field = Read(SymbolBits * 2);
                    bytes = field & StoredLengthMask;
                    if ((~field >> SymbolBits & StoredLengthMask) != bytes)
                        throw new InvalidDataException();
                    stage = Stage.Stored;
                    break;
                case Stage.Stored:
                    while (bytes > 0)
                    {
                        if (count == output.Length) return false;
                        output[count] = input.Take();
                        count++;
                        bytes--;
                    }
                    EndBlockData();
                    break;
                case Stage.DynamicCounts:
                    DynamicCounts();
                    break;
                case Stage.CodeLengths:
                    ReadCodeLengths();
                    break;
                case Stage.Alphabet:
                    ReadAlphabet();
                    break;
                case Stage.RepeatedLength:
                    RepeatLength();
                    break;
                case Stage.Symbol:
                    symbol = Decode(literals);
                    if (symbol == EndBlock)
                    {
                        EndBlockData();
                        break;
                    }
                    if (symbol > MaximumLengthSymbol) throw new InvalidDataException();
                    stage = symbol < EndBlock ? Stage.Literal : Stage.MatchLength;
                    break;
                case Stage.Literal:
                    if (count == output.Length) return false;
                    output[count++] = (byte)symbol;
                    stage = Stage.Symbol;
                    break;
                case Stage.MatchLength:
                    int index = symbol - FirstLength;
                    bytes = LengthBase[index] + Read(LengthExtra[index]);
                    stage = Stage.DistanceSymbol;
                    break;
                case Stage.DistanceSymbol:
                    symbol = Decode(distances);
                    if (symbol > MaximumDistanceSymbol) throw new InvalidDataException();
                    stage = Stage.Distance;
                    break;
                case Stage.Distance:
                    int extra = symbol < DirectDistanceSymbols ? 0 : (symbol >> 1) - 1;
                    distance = symbol < DirectDistanceSymbols ? symbol + 1
                        : ((PairedDistanceBase + (symbol & 1)) << extra) + Read(extra) + 1;
                    stage = Stage.Match;
                    break;
                case Stage.Match:
                    while (bytes > 0)
                    {
                        if (count == output.Length) return false;
                        output[count] = count >= distance ? output[count - distance] : history.Previous(distance - count);
                        count++;
                        bytes--;
                    }
                    stage = Stage.Symbol;
                    break;
                case Stage.End:
                    return true;
                default:
                    throw new InvalidDataException();
            }
        }
    }
}
