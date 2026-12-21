namespace Erlang;

internal readonly record struct ProcessOwnedTermSnapshot(
    int Nodes,
    int RootLeases,
    long NativeBytes,
    bool Closing
);
