using System.Buffers.Binary;

namespace Erlang;

internal static class BeamfileChunkReader
{
    internal static Term Read(Term input, Term identifier, CancellationToken cancellation)
    {
        // Native read_iff_list precedes binary validation, and accepts exactly
        // four proper byte cons cells; atoms/binary IDs are not converted.
        uint requested = ReadIdentifier(identifier);
        if (input is not BitString binary || !binary.IsBinary)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        cancellation.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> bytes = binary.ByteSpan;
        if (bytes.Length < BeamfileNativeNames.ChunkHeaderBytes
            || BinaryPrimitives.ReadUInt32BigEndian(bytes) != BeamfileNativeNames.FormId)
            return Term.A(BeamfileNativeNames.Undefined);
        int formLength = BinaryPrimitives.ReadInt32BigEndian(bytes[BeamfileNativeNames.WordBytes..]);
        if (formLength < BeamfileNativeNames.WordBytes || formLength > bytes.Length - BeamfileNativeNames.ChunkHeaderBytes)
            return Term.A(BeamfileNativeNames.Undefined);
        // Outer trailing bytes are ignored; every byte inside the declared form
        // is scanned, including chunks after a matching one. Last match wins.
        int end = BeamfileNativeNames.ChunkHeaderBytes + formLength;
        int position = BeamfileNativeNames.ChunkHeaderBytes;
        if (BinaryPrimitives.ReadUInt32BigEndian(bytes[position..]) != BeamfileNativeNames.BeamId)
            return Term.A(BeamfileNativeNames.Undefined);
        position += BeamfileNativeNames.WordBytes;
        int found = 0, foundLength = 0;
        while (position != end)
        {
            cancellation.ThrowIfCancellationRequested();
            if (end - position < BeamfileNativeNames.ChunkHeaderBytes)
                return Term.A(BeamfileNativeNames.Undefined);
            // C promotes signed Sint32 chunk_id to Uint (the VM word size).
            nuint actual = unchecked((nuint)(nint)BinaryPrimitives.ReadInt32BigEndian(bytes[position..]));
            int length = BinaryPrimitives.ReadInt32BigEndian(bytes[(position + BeamfileNativeNames.WordBytes)..]);
            position += BeamfileNativeNames.ChunkHeaderBytes;
            long storage = ((long)length + BeamfileNativeNames.AlignmentMask) & ~((long)BeamfileNativeNames.AlignmentMask);
            if (length < 0 || storage > end - position)
                return Term.A(BeamfileNativeNames.Undefined);
            if (actual == (nuint)requested)
            {
                found = position;
                foundLength = length;
            }
            position += (int)storage;
        }
        cancellation.ThrowIfCancellationRequested();

        return foundLength == 0 ? Term.A(BeamfileNativeNames.Undefined)
            : binary.SliceBits(found * BeamfileNativeNames.BitsPerByte, foundLength * BeamfileNativeNames.BitsPerByte);
    }

    private static uint ReadIdentifier(Term value)
    {
        uint result = 0;
        for (int index = 0; index < BeamfileNativeNames.WordBytes; index++)
        {
            if (value is not Cons cell || cell.Head is not Integer octet || octet.Value < byte.MinValue || octet.Value > byte.MaxValue)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            result = (result << BeamfileNativeNames.BitsPerByte) | (byte)octet.Value;
            value = cell.Tail;
        }
        if (value is not Nil) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return result;
    }
}
