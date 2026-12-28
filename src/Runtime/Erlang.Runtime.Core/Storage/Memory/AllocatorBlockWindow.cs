namespace Erlang;
// Metadata copied under the actual owning allocator lock. Extent is the actual
// native allocation request span owned/freed by that owner, never CRT overhead.
internal sealed record AllocatorBlockWindow(
    string Allocator,
    string Type,
    Term Identity,
    ulong Bytes,
    NativeBlockCarrier? Carrier = null,
    int Offset = 0
);
