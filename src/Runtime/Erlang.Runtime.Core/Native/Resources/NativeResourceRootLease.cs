namespace Erlang;

internal sealed class NativeResourceRootLease(NativeResourcePayload owner) : IDisposable
{
    // State transitions are serialized by the actual payload gate. A target
    // header may retire an unadmitted reservation before final publication.
    private NativeResourceRootLeaseState state;

    internal bool BelongsTo821(NativeResourcePayload selected) => ReferenceEquals(owner, selected);

    internal NativeResourceRootLeaseState State821 => state;

    internal void SetState821(NativeResourceRootLeaseState value) => state = value;

    internal void DisposeGuestGc536() => owner.ReleaseRootLease821(this, guestGc: true);

    internal void AdmitSuspensionAck172() => owner.AdmitReservedRoot821(this);

    public void Dispose() => owner.ReleaseRootLease821(this, guestGc: false);
}
