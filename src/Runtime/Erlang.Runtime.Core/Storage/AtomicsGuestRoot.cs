namespace Erlang;

// Canonical identity/data adapter only. It owns NO host/guest root and has NO
// finalizer. Actual registered process headers and host wrappers own leases.
internal sealed class AtomicsGuestRoot(RuntimeAtomicsOwner owner, AtomicsArray array)
{
    internal RuntimeAtomicsOwner Owner { get; } = owner;
    internal AtomicsArray Array { get; } = array;
    internal ProcessRuntime Runtime586 => Array.Runtime586;

    internal AtomicsBackingLease RetainGuest586() => Array.RetainBacking586(AtomicsLeaseKind.Guest);

    internal AtomicsHostCustody RetainHost586() => new(this);

    internal nint MagicBinary586(AtomicsBackingLease lease) => Array.ReadMagicBinary586(lease);

    internal IReadOnlyList<uint> MagicNumbers586(AtomicsBackingLease lease) => Array.ReadMagicNumbers586(lease);
}
