namespace Erlang;

// Canonical identity/data adapter only. It owns NO host/guest root and has NO
// finalizer. Actual registered process headers and host wrappers own leases.
internal sealed class CountersGuestRoot(RuntimeCountersOwner owner, CountersArray array)
{
    internal RuntimeCountersOwner Owner { get; } = owner;
    internal CountersArray Array { get; } = array;
    internal ProcessRuntime Runtime596 => Array.Runtime596;

    internal CountersBackingLease RetainGuest596() => Array.RetainBacking596(CountersLeaseKind.Guest);

    internal CountersHostCustody RetainHost596() => new(this);

    internal nint MagicBinary596(CountersBackingLease lease) => Array.ReadMagicBinary596(lease);

    internal IReadOnlyList<uint> MagicNumbers596(CountersBackingLease lease) => Array.ReadMagicNumbers596(lease);
}
