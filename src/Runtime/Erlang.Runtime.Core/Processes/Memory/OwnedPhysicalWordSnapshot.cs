namespace Erlang;

internal readonly record struct OwnedPhysicalWordSnapshot(
    long ReservedWords,
    long LiveTermCells,
    long LiveEncodedHeaderWords,
    long LivePhysicalWords,
    int Blocks,
    long RootedTermHandles,
    long LiveRawNumericWords556 = 0
);
