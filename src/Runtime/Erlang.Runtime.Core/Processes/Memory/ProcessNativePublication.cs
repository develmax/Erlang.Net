namespace Erlang;

internal sealed class ProcessNativePublication : IDisposable
{
    private readonly ProcessTermHeap owner;
    private readonly ProcessNativeHeader[] inserted;
    private readonly NativeOffheapHeader[]? promoted;
    private readonly ResourceBinaryDescriptor[]? binaryPromoted;
    private readonly ManagedFunctionDispatchEntry[]? functionPromoted;
    private bool committed;

    internal ProcessNativePublication(
        ProcessTermHeap owner,
        ProcessNativeHeader[] inserted,
        NativeOffheapHeader[]? promoted = null,
        ResourceBinaryDescriptor[]? binaryPromoted = null
    )
        : this(
            owner,
            inserted,
            promoted,
            binaryPromoted,
            null
        )
    {
    }

    internal ProcessNativePublication(
        ProcessTermHeap owner,
        ProcessNativeHeader[] inserted,
        NativeOffheapHeader[]? promoted,
        ResourceBinaryDescriptor[]? binaryPromoted,
        ManagedFunctionDispatchEntry[]? functionPromoted
    )
    {
        this.owner = owner;
        this.inserted = inserted;
        this.promoted = promoted;
        this.binaryPromoted = binaryPromoted;
        this.functionPromoted = functionPromoted;
    }

    internal void Commit524()
    {
        if (promoted is not null)
            foreach (var header in promoted)
                owner.PublishOffheapHeader(header);
        if (binaryPromoted is not null) foreach (var descriptor in binaryPromoted) descriptor.Published = true;
        if (functionPromoted is not null) foreach (var entry in functionPromoted) entry.Published = true;
        committed = true;
    }

    public void Dispose()
    {
        if (committed) return;
        committed = true;
        owner.RollbackNativeHeaders524(inserted);
    }
}
