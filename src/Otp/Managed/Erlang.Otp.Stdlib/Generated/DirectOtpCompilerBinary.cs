using System.Numerics;
using static Erlang.BitStringLayout;

namespace Erlang;

internal static class DirectOtpCompilerBinary
{
    internal readonly record struct Part(Term Value, int? Width, bool WholeBytes)
    {
        internal static Part Integer(Term value, int width) => new(value, width, true);

        internal static Part Bytes(Term value) => new(value, null, true);

        internal static Part Bits(Term value) => new(value, null, false);
    }

    // In a matching context an invalid size or a truncated binary simply
    // leaves the pattern unselected. A trailing /binary must be byte aligned.
    internal static bool ReadInteger(
        Term value,
        Term length,
        bool signed,
        out Term number,
        out Term rest
    )
    {
        if (value is not BitString bits || length is not Integer size || size.Value < 0
            || size.Value > bits.BitLength || (bits.BitLength - (int)size.Value) % BitsPerByte != 0)
        {
            number = Nil.Value;
            rest = Nil.Value;

            return false;
        }
        int width = (int)size.Value;
        var prefix = bits.SliceBits(0, width);
        int padding = (BitsPerByte - width % BitsPerByte) % BitsPerByte;
        var result = new BigInteger(prefix.ByteSpan, isUnsigned: !signed, isBigEndian: true);
        number = new Integer(result >> padding);
        rest = bits.SliceBits(width, bits.BitLength - width);

        return true;
    }

    internal static Term Build(ProcessContext context, CollectionFrame frame, ReadOnlySpan<Part> parts)
    {
        long bits = 0;
        int index = 0;
        foreach (var part in parts)
        {
            index++;
            if (part.Width is int width && part.Value is Integer)
            {
                bits += width;
                continue;
            }
            if (part.Width is null && part.Value is BitString data && (!part.WholeBytes || data.IsBinary))
            {
                bits += data.BitLength;
                continue;
            }
            using var origin = frame.Enter(context);
            throw BeamBinaryConstructionValues.CaptureFailure(
                context,
                new ErlangException(ErlangErrorReasons.BadArgument),
                index,
                part.Width is null ? BeamBinaryNames.BinarySegment : BeamBinaryNames.IntegerSegment,
                part.Value
            );
        }
        if (bits > int.MaxValue)
            throw frame.Error(context, Term.A(ErlangErrorReasons.SystemLimit));
        var target = new byte[(bits + BitsPerByte - 1) / BitsPerByte];
        int offset = 0;
        foreach (var part in parts)
        {
            if (part.Value is Integer integer)
            {
                int width = part.Width!.Value;
                var value = integer.Value;
                for (int end = width; end > 0; end -= BitsPerByte)
                {
                    var octet = (byte)(value & byte.MaxValue);
                    PutByte(target, offset + end - BitsPerByte, octet);
                    value >>= BitsPerByte;
                }
                offset += width;
            }
            else
            {
                var data = (BitString)part.Value;
                if (offset % BitsPerByte == 0)
                    data.ByteSpan.CopyTo(target.AsSpan(offset / BitsPerByte));
                else
                {
                    int position = offset;
                    foreach (byte octet in data.ByteSpan)
                    {
                        PutByte(target, position, octet);
                        position += BitsPerByte;
                    }
                }
                offset += data.BitLength;
            }
        }

        return new BitString(target, (int)bits);
    }

    private static void PutByte(byte[] bytes, int offset, byte octet)
    {
        int index = offset / BitsPerByte;
        int shift = offset % BitsPerByte;
        bytes[index] |= (byte)(octet >> shift);
        if (shift > 0 && index + 1 < bytes.Length)
            bytes[index + 1] |= (byte)(octet << (BitsPerByte - shift));
    }
}
