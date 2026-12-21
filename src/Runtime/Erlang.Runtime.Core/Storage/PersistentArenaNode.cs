namespace Erlang;

internal sealed record PersistentArenaNode(
    PersistentArenaKind Kind,
    byte[] Data,
    Term[] Children,
    int Root = PersistentArenaNames.MissingRoot,
    long Auxiliary = 0
);
