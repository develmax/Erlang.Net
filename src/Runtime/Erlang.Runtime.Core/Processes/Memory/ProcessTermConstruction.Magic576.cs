namespace Erlang;

internal sealed partial class ProcessTermConstruction
{
    private readonly ProcessTermConstruction? magicOwner576;
    private List<NativeOffheapHeader>? createdMagic576;

    internal void PrepareMagicTracking576()
    {
        ProcessTermConstruction owner = magicOwner576 ?? this;
        (owner.createdMagic576 ??= new()).EnsureCapacity(checked((owner.createdMagic576?.Count ?? 0) + 1));
    }

    internal void TrackMagic576(NativeOffheapHeader value)
        => (magicOwner576 ?? this).createdMagic576!.Add(value);

    internal void RollbackMagic576()
    {
        if (magicOwner576 is not null || createdMagic576 is not { Count: > 0 } created)
            return;
        // Forks share this transaction's exact capability and rollback owner.
        // Actual published destination roots have already promoted their nodes.
        created[0].Owner.RollbackMagicReferences576(created);
        created.Clear();
    }
}
