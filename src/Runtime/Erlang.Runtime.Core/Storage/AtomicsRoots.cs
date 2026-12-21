namespace Erlang;

internal static class AtomicsRoots
{
    internal static bool Contains586(Term source)
    {
        var traversal = new ResourceRootTraversal(source);
        while (traversal.TryPop(out Term? value))
        {
            if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Atomics413 })
                return true;
            traversal.EnqueueChildren(value);
        }

        return false;
    }

    internal static AtomicsGuestRoot? Direct586(Term value, ProcessRuntime? expected = null)
    {
        if (value is not ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Atomics413 } reference)
            return null;
        AtomicsGuestRoot backing = reference.AtomicsBacking586
            ?? throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
        if (expected is not null && !ReferenceEquals(backing.Runtime586, expected))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        if (reference.OwnedStorage562 is { } storage)
        {
            if (storage is not ProcessTermSequence || storage.Owner is not ProcessTermHeap heap)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);

            return heap.ReadAtomicsMagic586(reference, backing);
        }

        return backing;
    }

    internal static IDisposable? RetainGraph586(
        Term source,
        ProcessRuntime? expected,
        bool skipOwned,
        bool host = false
    )
    {
        var roots = new HashSet<AtomicsGuestRoot>(ReferenceEqualityComparer.Instance);
        var traversal = new ResourceRootTraversal(source);
        while (traversal.TryPop(out Term? value))
        {
            if (Direct586(value, expected) is { } root && (!skipOwned || !ProcessTermHeap.HasOwnedMagicReference576(value)))
                roots.Add(root);
            traversal.EnqueueChildren(value);
        }
        if (roots.Count == 0)
            return null;
        var leases = new IDisposable[roots.Count];
        int count = 0;
        try
        {
            foreach (AtomicsGuestRoot root in roots)
                leases[count++] = host ? root.RetainHost586() : root.RetainGuest586();

            return new NativeResourceRootSet(leases);
        }
        catch (Exception original)
        {
            Exception? cleanupFailure = null;
            for (int index = count - 1; index >= 0; index--)
            {
                try
                {
                    leases[index].Dispose();
                }
                catch (Exception failure)
                {
                    cleanupFailure ??= failure;
                }
            }
            if (cleanupFailure is not null)
                throw new AggregateException(original, cleanupFailure);
            throw;
        }
    }

    internal static ResourceReferenceTerm HostCopy586(ResourceReferenceTerm source, AtomicsHostCopyTransaction? transaction591 = null)
    {
        AtomicsGuestRoot backing = Direct586(source)
            ?? throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
        var identity = new ReferenceTerm(source);
        transaction591?.Reserve591();
        AtomicsHostCustody lease = backing.RetainHost586();
        try
        {
            var result = new ResourceReferenceTerm(source.Entry, identity, lease);
            transaction591?.TrackPrepared591(lease);

            return result;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }
}
