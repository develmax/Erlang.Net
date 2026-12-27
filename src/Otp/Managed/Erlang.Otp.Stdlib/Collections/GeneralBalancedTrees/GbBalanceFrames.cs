namespace Erlang;

internal sealed record GbBalanceFrames(
    CollectionFrame Caller,
    CollectionFrame List,
    CollectionFrame Clause,
    CollectionFrame Left,
    CollectionFrame Right,
    CollectionFrame? InvalidBranch = null,
    CollectionFrame? InvalidLeaf = null,
    string? InvalidOrder = null
);
