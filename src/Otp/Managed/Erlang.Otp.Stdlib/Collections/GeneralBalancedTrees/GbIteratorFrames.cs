namespace Erlang;

internal sealed record GbIteratorFrames(
    CollectionFrame Start,
    CollectionFrame StartFrom,
    CollectionFrame Next,
    CollectionFrame Forward,
    CollectionFrame Backward,
    CollectionFrame ForwardFrom,
    CollectionFrame BackwardFrom,
    CollectionFrame ForwardCall,
    CollectionFrame BackwardCall,
    CollectionFrame ForwardFromCall,
    CollectionFrame BackwardFromCall,
    CollectionFrame ForwardNext,
    CollectionFrame BackwardNext
);
