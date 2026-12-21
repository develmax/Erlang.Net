namespace Erlang;

// Public callbacks and snapshots must export every supported magic-resource
// family through owning Host copies, including counters-only message graphs.
internal static class ResourceHostCopy
{
    internal static bool Requires(Term value)
        => NativeResourceRoots.Contains524(value)
            || AtomicsRoots.Contains586(value)
            || CountersRoots.Contains596(value)
            || ReMagicRoots.Contains597(value)
            || BinaryProgramRoots.Contains598(value)
            || PreparedLoaderRoots.Contains807(value);
}
