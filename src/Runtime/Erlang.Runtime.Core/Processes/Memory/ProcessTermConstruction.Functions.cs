namespace Erlang;

internal sealed partial class ProcessTermConstruction
{
    private List<ProcessTermSequence>? createdFunctions;

    internal void PrepareFunctionTracking()
    {
        ProcessTermConstruction owner = magicOwner576 ?? this;
        (owner.createdFunctions ??= new()).EnsureCapacity(checked((owner.createdFunctions?.Count ?? 0) + 1));
    }

    internal void TrackFunction(ProcessTermSequence block) => (magicOwner576 ?? this).createdFunctions!.Add(block);

    internal void RollbackFunctions()
    {
        if (magicOwner576 is not null || createdFunctions is not { Count: > 0 } created) return;
        ((ProcessTermHeap)created[0].Owner).RollbackFunctionBlocks(created);
        created.Clear();
    }
}
