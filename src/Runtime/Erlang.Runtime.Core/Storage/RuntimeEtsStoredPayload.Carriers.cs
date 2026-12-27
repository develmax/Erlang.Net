using System.Runtime.CompilerServices;

namespace Erlang;

internal sealed partial class RuntimeEtsStoredPayload
{
    private readonly int nodeCount;
    private int nodeOffset;

    internal long CarrierBytes => compressed438 is { } compressed
        ? compressed.EncodedLength
        : (long)nodeCount * Unsafe.SizeOf<RuntimeEtsStoredNode>();

    internal static Array AllocateCarrier(int bytes, bool compressed)
        => compressed
            ? new byte[bytes]
            : new RuntimeEtsStoredNode[bytes / Unsafe.SizeOf<RuntimeEtsStoredNode>()];

    internal int MoveTo(Array carrier, int offset)
    {
        if (compressed438 is { } compressed)
            return compressed.MoveTo((byte[])carrier, offset);
        var array = (RuntimeEtsStoredNode[])carrier;
        var source = nodes ?? throw new ObjectDisposedException(nameof(RuntimeEtsStoredPayload));
        source.AsSpan(nodeOffset, nodeCount).CopyTo(array.AsSpan(offset));
        nodes = array;
        nodeOffset = offset;

        return offset + nodeCount;
    }

    private ReadOnlySpan<RuntimeEtsStoredNode> OwnedNodes()
    {
        var array = Volatile.Read(ref nodes) ?? throw new ObjectDisposedException(nameof(RuntimeEtsStoredPayload));

        return array.AsSpan(nodeOffset, nodeCount);
    }
}
