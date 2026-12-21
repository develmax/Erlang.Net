namespace Erlang;

internal sealed record NifAllocationScanOwner(long Membership, WeakReference<NifNativeAllocationOwner> Owner, string Module);
