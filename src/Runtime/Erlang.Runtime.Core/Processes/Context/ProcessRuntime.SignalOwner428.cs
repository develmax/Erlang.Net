namespace Erlang;

public sealed partial class ProcessRuntime
{
    private readonly Dictionary<ProcessContext, ProcessSignalOwnerLease> signalOwners428 = new();

    private ProcessSignalOwnerLease? TryBeginSignalOwner428(ProcessContext target, bool dirtyHandler = false)
    {
        lock (gate)
        {
            if (!ReferenceEquals(target.Runtime, this)) throw new ArgumentException(RuntimeActorControlNames.Foreign, nameof(target));
            if (signalOwners428.ContainsKey(target)) return null;
            var owner = new ProcessSignalOwnerLease(this, target, dirtyHandler);
            signalOwners428.Add(target, owner);

            return owner;
        }
    }

    internal void ReleaseSignalOwner428(ProcessContext target, ProcessSignalOwnerLease lease)
    {
        lock (gate)
        {
            if (signalOwners428.TryGetValue(target, out var found) && ReferenceEquals(found, lease))
                signalOwners428.Remove(target);
            if (!lease.DirtyHandler) NotifyDirtySignalHandler428(target, null);
        }
    }
}
