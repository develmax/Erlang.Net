namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private ResourceReferenceTerm CreateCountersMagic596(ResourceReferenceTerm source, ProcessTermConstruction construction)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (closing || !frames.Contains(construction.Frame517) || construction.Frame517.IsDisposed
            || !construction.Contains(source))
            throw new InvalidOperationException(MagicReferenceNames.MissingCustody);
        CountersGuestRoot backing = CountersRoots.Direct596(source, runtime)
            ?? throw new InvalidOperationException(CountersOwnershipNames.Foreign);
        if (!ReferenceEquals(source.Entry.Owner, runtime.ReferenceResources))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        RequireReferencePlatform562();
        construction.PrepareMagicTracking576();
        magicReferences576.EnsureCapacity(checked(magicReferences576.Count + 1));
        magicAddresses576.EnsureCapacity(checked(magicAddresses576.Count + 1));
        CountersBackingLease? lease = backing.RetainGuest596();
        ProcessTermSequence? block = null;
        NativeOffheapHeader? node = null;
        nint previous = magicOffHeap576;
        bool byIdentity = false, byAddress = false, linked = false;
        try
        {
            nint binary = backing.MagicBinary596(lease);
            IReadOnlyList<uint> numbers = backing.MagicNumbers596(lease);
            if (numbers.Count != OrdinaryReferenceNames.NumberCount
                || (numbers[1] & ReferenceNumberLayout.MagicMarker) == 0
                || binary == 0 || ((nuint)binary & (nuint)(IntPtr.Size - 1)) != 0)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            block = AllocateEncoded526([], [NativeOffheapNames.Header(NativeOffheapKind.MagicReference)], [(nuint)binary, (nuint)previous]);
            nint address = CaptureRawAddress571(block, 0, MagicReferenceNames.Words).Address571;
            node = new(
                this,
                block,
                backing,
                binary,
                address,
                lease
            );
            magicReferences576.Add(block.Identity, node);
            byIdentity = true;
            magicAddresses576.Add(address, node);
            byAddress = true;
            construction.TrackMagic576(node);
            magicOffHeap576 = address;
            linked = true;
            lease = null;
            var result = new ResourceReferenceTerm(source.Entry, block);
            node.MagicTerm = result;
            construction.Publish(result);

            return result;
        }
        catch (Exception original)
        {
            if (node?.Published == true)
                throw;
            if (linked)
                magicOffHeap576 = previous;
            if (byAddress)
                magicAddresses576.Remove(node!.Address);
            if (byIdentity)
                magicReferences576.Remove(block!.Identity);
            Exception? blockFailure = null, leaseFailure = null;
            try
            {
                if (block is not null) ReleaseRegisteredHeader526(block);
            }
            catch (Exception cleanup)
            {
                blockFailure = cleanup;
            }
            try
            {
                if (node is not null) node.Release576(false);
                else lease?.Dispose();
            }
            catch (Exception cleanup)
            {
                leaseFailure = cleanup;
            }
            if (blockFailure is not null && leaseFailure is not null)
                throw new AggregateException(original, blockFailure, leaseFailure);
            if (blockFailure is not null || leaseFailure is not null)
                throw new AggregateException(original, blockFailure ?? leaseFailure!);
            throw;
        }
    }

    internal CountersGuestRoot ReadCountersMagic596(ResourceReferenceTerm reference, CountersGuestRoot expected)
    {
        lock (Gate)
        {
            if (reference.OwnedStorage562 is not ProcessTermSequence block)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            NativeOffheapHeader node = RequireMagicReference576(block);
            if (!ReferenceEquals(node.MagicTerm, reference) || !ReferenceEquals(node.Counters596, expected))
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            _ = node.ReadNumbers586();

            return expected;
        }
    }
}
