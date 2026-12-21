namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private ResourceReferenceTerm CreatePreparedMagic807(ResourceReferenceTerm source, ProcessTermConstruction construction)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (closing || !frames.Contains(construction.Frame517) || construction.Frame517.IsDisposed
            || !construction.Contains(source))
            throw new InvalidOperationException(MagicReferenceNames.MissingCustody);
        PreparedLoaderOwner backing = PreparedLoaderRoots.Direct807(source, runtime)
            ?? throw new InvalidOperationException(PreparedLoaderNames.Invalid);
        if (!ReferenceEquals(source.Entry.Owner, runtime.ReferenceResources))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        RequireReferencePlatform562();
        construction.PrepareMagicTracking576();
        magicReferences576.EnsureCapacity(checked(magicReferences576.Count + 1));
        magicAddresses576.EnsureCapacity(checked(magicAddresses576.Count + 1));
        PreparedLoaderLease? lease = backing.Retain807(PreparedLoaderLeaseKind.Guest);
        ProcessTermSequence? block = null;
        NativeOffheapHeader? node = null;
        nint previous = magicOffHeap576;
        bool byIdentity = false, byAddress = false, linked = false;
        try
        {
            nint binary = backing.ReadBinary807(lease);
            IReadOnlyList<uint> numbers = backing.ReadNumbers807(lease);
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
        catch
        {
            if (node?.Published == true)
                throw;
            if (linked)
                magicOffHeap576 = previous;
            if (byAddress)
                magicAddresses576.Remove(node!.Address);
            if (byIdentity)
                magicReferences576.Remove(block!.Identity);
            if (block is not null)
                ReleaseRegisteredHeader526(block);
            if (node is not null)
                node.Release576(false);
            else
                lease?.Dispose();
            throw;
        }
    }

    internal PreparedLoaderOwner ReadPreparedMagic807(ResourceReferenceTerm reference, PreparedLoaderOwner expected)
    {
        lock (Gate)
        {
            if (reference.OwnedStorage562 is not ProcessTermSequence block)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            NativeOffheapHeader node = RequireMagicReference576(block);
            if (!ReferenceEquals(node.MagicTerm, reference) || !ReferenceEquals(node.Prepared807, expected))
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            _ = node.ReadNumbers586();

            return expected;
        }
    }
}
