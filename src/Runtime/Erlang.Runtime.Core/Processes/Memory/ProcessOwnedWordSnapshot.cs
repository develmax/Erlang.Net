namespace Erlang;

internal readonly record struct ProcessOwnedWordSnapshot(
    int WordBytes,
    long ReservedWords,
    long RootedWords,
    int ActiveLeases,
    bool Closing
);
