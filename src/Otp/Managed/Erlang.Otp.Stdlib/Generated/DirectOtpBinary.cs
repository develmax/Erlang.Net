using System.Buffers.Binary;
using static Erlang.DirectOtpBinaryLayout;

namespace Erlang;

// Fixed integer segments followed by a binary tail. A failing match moves
// to the next source clause without raising an arithmetic or range error.
internal static class DirectOtpBinary
{
    internal static (Term High, Term Low) Nibbles(ProcessContext context, CollectionFrame site, Term value)
    {
        if (value is not Integer integer)
        {
            using var origin = site.Enter(context);
            throw BeamBinaryConstructionValues.CaptureFailure(
                context,
                new ErlangException(ErlangErrorReasons.BadArgument),
                1,
                BeamBinaryNames.IntegerSegment,
                value
            );
        }
        int bits = (int)(integer.Value & byte.MaxValue);

        return (Term.I(bits >> Nibble), Term.I(bits & NibbleMask));
    }

    internal static bool Prefix(
        Term value,
        int width,
        bool little,
        bool signed,
        out Term number,
        out Term rest
    )
    {
        if (value is not BitString { IsBinary: true } bits || width is not (Word or DoubleWord) || bits.BitLength < width)
        {
            number = Nil.Value;
            rest = Nil.Value;

            return false;
        }
        var bytes = bits.ByteSpan;
        long integer = (width, little, signed) switch
        {
            (Word, true, true) => BinaryPrimitives.ReadInt16LittleEndian(bytes),
            (Word, true, false) => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
            (Word, false, true) => BinaryPrimitives.ReadInt16BigEndian(bytes),
            (Word, false, false) => BinaryPrimitives.ReadUInt16BigEndian(bytes),
            (DoubleWord, true, true) => BinaryPrimitives.ReadInt32LittleEndian(bytes),
            (DoubleWord, true, false) => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            (DoubleWord, false, true) => BinaryPrimitives.ReadInt32BigEndian(bytes),
            _ => BinaryPrimitives.ReadUInt32BigEndian(bytes)
        };
        number = Term.I(integer);
        rest = bits.SliceBits(width, bits.BitLength - width);

        return true;
    }
}
