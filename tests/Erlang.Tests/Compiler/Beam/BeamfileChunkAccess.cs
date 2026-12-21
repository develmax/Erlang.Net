using System.Buffers.Binary;

namespace Erlang.Tests;

internal static class BeamfileChunkAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(BeamfileChunkNames.Failure);
    }

    internal static ErlangFunction Capture(ProcessRuntime runtime)
    {
        object?[] arguments = [runtime, BeamfileChunkNames.Module, BeamfileChunkNames.Function, BeamfileChunkNames.Arity, null];
        bool found = (bool)typeof(ProcessRuntime).Assembly.GetType(BeamfileChunkNames.RuntimeType, true)!
            .GetMethod(BeamfileChunkNames.Capture, BeamfileChunkNames.Static)!.Invoke(null, arguments)!;
        Require(found && arguments[4] is ErlangFunction);

        return (ErlangFunction)arguments[4]!;
    }

    internal static Term Identifier => Cons.From(BeamfileChunkNames.Identifier.Select(letter => Term.I(letter)));

    internal static byte[] Chunk(uint id, byte[] data)
    {
        byte[] result = new byte[BeamfileChunkNames.HeaderBytes + ((data.Length + 3) & ~3)];
        BinaryPrimitives.WriteUInt32BigEndian(result, id);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(BeamfileChunkNames.WordBytes), data.Length);
        data.CopyTo(result, BeamfileChunkNames.HeaderBytes);

        return result;
    }

    internal static byte[] Form(params byte[][] chunks)
    {
        int body = BeamfileChunkNames.WordBytes + chunks.Sum(chunk => chunk.Length);
        byte[] result = new byte[BeamfileChunkNames.HeaderBytes + body];
        BinaryPrimitives.WriteUInt32BigEndian(result, BeamfileChunkNames.FormId);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(BeamfileChunkNames.WordBytes), body);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(BeamfileChunkNames.HeaderBytes), BeamfileChunkNames.BeamId);
        int offset = BeamfileChunkNames.HeaderBytes + BeamfileChunkNames.WordBytes;
        foreach (byte[] chunk in chunks)
        {
            chunk.CopyTo(result, offset);
            offset += chunk.Length;
        }

        return result;
    }

    internal static BitString Unaligned(byte[] value)
    {
        byte[] container = new byte[value.Length + 1];
        container[0] = 128;
        for (int index = 0; index < value.Length; index++)
        {
            container[index] |= (byte)(value[index] >> 1);
            container[index + 1] |= (byte)(value[index] << 7);
        }

        return new BitString(container).SliceBits(1, value.Length * BeamfileChunkNames.ByteBits);
    }
}
