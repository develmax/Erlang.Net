namespace Erlang;

internal static class CountersRoots
{
    internal static bool Contains596(Term source)
    {
        var traversal = new ResourceRootTraversal(source);
        while (traversal.TryPop(out Term? value))
        {
            if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Counters421 })
                return true;
            traversal.EnqueueChildren(value);
        }

        return false;
    }

    internal static CountersGuestRoot? Direct596(Term value, ProcessRuntime? expected = null)
    {
        if (value is not ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Counters421 } reference)
            return null;
        CountersGuestRoot backing = reference.CountersBacking596
            ?? throw new InvalidOperationException(CountersOwnershipNames.Foreign);
        if (expected is not null && !ReferenceEquals(backing.Runtime596, expected))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        if (reference.OwnedStorage562 is { } storage)
        {
            if (storage is not ProcessTermSequence || storage.Owner is not ProcessTermHeap heap)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);

            return heap.ReadCountersMagic596(reference, backing);
        }

        return backing;
    }

    internal static IDisposable? RetainGraph596(
        Term source,
        ProcessRuntime? expected,
        bool skipOwned,
        bool host = false
    )
    {
        var roots = new HashSet<CountersGuestRoot>(ReferenceEqualityComparer.Instance);
        var traversal = new ResourceRootTraversal(source);
        while (traversal.TryPop(out Term? value))
        {
            if (Direct596(value, expected) is { } root && (!skipOwned || !ProcessTermHeap.HasOwnedMagicReference576(value)))
                roots.Add(root);
            traversal.EnqueueChildren(value);
        }
        if (roots.Count == 0)
            return null;
        var leases = new IDisposable[roots.Count];
        int count = 0;
        try
        {
            foreach (CountersGuestRoot root in roots)
                leases[count++] = host ? root.RetainHost596() : root.RetainGuest596();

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

    internal static ResourceReferenceTerm HostCopy596(ResourceReferenceTerm source, AtomicsHostCopyTransaction? transaction591 = null)
    {
        CountersGuestRoot backing = Direct596(source)
            ?? throw new InvalidOperationException(CountersOwnershipNames.Foreign);
        var identity = new ReferenceTerm(source);
        transaction591?.Reserve591();
        CountersHostCustody lease = backing.RetainHost596();
        try
        {
            var result = new ResourceReferenceTerm(source.Entry, identity, lease);
            transaction591?.TrackCountersPrepared596(lease);

            return result;
        }
        catch (Exception original)
        {
            try
            {
                lease.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }
}
