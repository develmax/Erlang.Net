namespace Erlang;

internal sealed class NativeResourceTypeOpen(
    NativeResourceType type,
    NativeResourceCallbackVersion version,
    bool created,
    LinkedListNode<NativeResourceType>? node,
    int publicationFailureIndex
)
{
    internal int PublicationFailureIndex527 { get; } = publicationFailureIndex;
    internal NativeResourceType Type527 { get; } = type;
    internal NativeResourceCallbackVersion Version527 { get; } = version;
    internal bool Created527 { get; } = created;
    internal LinkedListNode<NativeResourceType>? Node527 { get; } = node;
    internal NativeResourceCallbackVersion? Previous527;
    internal Exception? RollbackVersionFailure527;
    internal Exception? RollbackPendingFailure527;
    internal Exception? RollbackTypeFailure527;
}
