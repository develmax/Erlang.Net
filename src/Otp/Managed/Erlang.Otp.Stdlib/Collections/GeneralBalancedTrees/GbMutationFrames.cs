namespace Erlang;

internal sealed record GbMutationFrames(
    CollectionFrame Caller,
    CollectionFrame Left,
    CollectionFrame Right,
    CollectionFrame Failure
);
