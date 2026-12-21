namespace Erlang;

// A read snapshot authenticated by the actual source heap while its queue
// operation is held. This DTO does not own a native reference or pin bytes.
internal sealed record ReadonlyTraceBinary(
    BitString Source,
    OrdinaryBinaryBacking Owner,
    BinaryBacking Backing,
    ResourceBitsRead Bits
);
