namespace Erlang;

// Safety/lifetime bindings, not semantic offset/length mirrors. Every getter
// reads current actual SubBits words and validates its linked BinRef first.
internal sealed class ResourceBinaryDescriptor(
    ProcessTermHeap owner,
    ProcessTermSequence block,
    NativeOffheapHeader binRef,
    BinaryBacking backing,
    nint data,
    int bytes
)
{
    internal ProcessTermHeap Owner { get; } = owner;
    internal ProcessTermSequence Block { get; } = block;
    internal NativeOffheapHeader BinRef { get; } = binRef;
    internal BinaryBacking Backing { get; } = backing;
    private readonly nint resourceData = data;
    internal nint Data => BinRef.OrdinaryBinary is INativeBinaryStorage ordinary ? ordinary.Pointer524 : resourceData;
    private readonly int resourceBytes = bytes;
    internal int Bytes => BinRef.OrdinaryBinary is INativeBinaryStorage ordinary ? ordinary.DataLength524 : resourceBytes;
    internal bool Published { get; set; }
}
