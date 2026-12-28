namespace Erlang;

internal sealed record EtsCursorRow(
    int Slot,
    Term Key,
    TupleTerm Row,
    RuntimeEtsObjectSlot? Source
);
