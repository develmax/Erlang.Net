namespace Erlang;

internal sealed class ProcessNativeCollection(
    ProcessTermHeap owner,
    ProcessNativeHeader[] dead,
    ProcessNativeHeader[] survivors,
    bool major,
    long nextHighWater,
    long previousHighWater
)
{
    internal void Commit524() => owner.CommitNativeCollection524(
        dead,
        survivors,
        major,
        nextHighWater,
        previousHighWater
    );
}
