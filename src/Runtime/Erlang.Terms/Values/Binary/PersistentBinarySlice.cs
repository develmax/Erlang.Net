namespace Erlang;

internal readonly record struct PersistentBinarySlice(
    PersistentBinaryBacking? Backing,
    long BitOffset,
    int BitLength
);
