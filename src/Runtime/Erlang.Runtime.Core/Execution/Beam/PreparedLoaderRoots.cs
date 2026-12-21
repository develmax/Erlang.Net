namespace Erlang;

internal static class PreparedLoaderRoots
{
    internal static PreparedLoaderOwner? Direct807(Term value, ProcessRuntime? expected = null)
    {
        if (value is not ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.PreparedBeam } reference) return null;
        PreparedLoaderOwner owner = reference.PreparedBacking807 ?? throw new InvalidOperationException(PreparedLoaderNames.Invalid);
        if (expected is not null && !ReferenceEquals(owner.Runtime807, expected))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        if (reference.PreparedHost807 is { } host && !host.Owns807(owner))
            throw new ObjectDisposedException(PreparedLoaderNames.Closed);
        if (reference.OwnedStorage562 is { } storage)
        {
            if (storage is not ProcessTermSequence || storage.Owner is not ProcessTermHeap heap)
                throw new InvalidOperationException(PreparedLoaderNames.Invalid);

            return heap.ReadPreparedMagic807(reference, owner);
        }

        return owner;
    }

    internal static bool Contains807(Term source)
    {
        if (!PreparedLoaderOwner.AnyLive807) return false;
        var traversal = new ResourceRootTraversal(source);
        while (traversal.TryPop(out Term? value))
        {
            if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.PreparedBeam }) return true;
            traversal.EnqueueChildren(value);
        }

        return false;
    }

    internal static IDisposable? RetainGraph807(
        Term source,
        ProcessRuntime? expected,
        bool skipOwned,
        bool host
    )
    {
        if (!PreparedLoaderOwner.AnyLive807) return null;
        var roots = new HashSet<PreparedLoaderOwner>(ReferenceEqualityComparer.Instance);
        var traversal = new ResourceRootTraversal(source);
        while (traversal.TryPop(out Term? value))
        {
            if (Direct807(value, expected) is { } owner && (!skipOwned || !ProcessTermHeap.HasOwnedMagicReference576(value)))
                roots.Add(owner);
            traversal.EnqueueChildren(value);
        }
        if (roots.Count == 0) return null;
        var leases = new IDisposable[roots.Count];
        var failures = new List<Exception>(checked(roots.Count + 1));
        int count = 0;
        try
        {
            foreach (PreparedLoaderOwner owner in roots)
                leases[count++] = owner.Retain807(host ? PreparedLoaderLeaseKind.Host : PreparedLoaderLeaseKind.Guest);

            return new NativeResourceRootSet(leases);
        }
        catch (Exception primary)
        {
            failures.Add(primary);
            while (count != 0)
                try
                {
                    leases[--count].Dispose();
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (failures.Count > 1) throw new AggregateException(failures);
            throw;
        }
    }

    internal static ResourceReferenceTerm HostCopy807(ResourceReferenceTerm source, AtomicsHostCopyTransaction? transaction = null)
    {
        PreparedLoaderOwner owner = Direct807(source) ?? throw new InvalidOperationException(PreparedLoaderNames.Invalid);
        var identity = new ReferenceTerm(source);
        transaction?.Reserve591();
        var host = new PreparedLoaderHost(owner);
        try
        {
            var result = new ResourceReferenceTerm(source.Entry, identity, host);
            transaction?.TrackPreparedLoader807(host);

            return result;
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }
}
