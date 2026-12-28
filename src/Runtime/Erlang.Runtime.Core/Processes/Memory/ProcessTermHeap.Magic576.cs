namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly Dictionary<long, NativeOffheapHeader> magicReferences576 = new();
    private readonly Dictionary<nint, NativeOffheapHeader> magicAddresses576 = new();
    private nint magicOffHeap576;

    internal bool IsNativeMagicReference576(Term value)
        => value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.NativeResource524 or ReferenceResourceKind.Atomics413 or ReferenceResourceKind.Counters421 or ReferenceResourceKind.Regex411 or ReferenceResourceKind.BinarySearchPattern or ReferenceResourceKind.PreparedBeam };

    internal static bool HasOwnedMagicReference576(Term value)
        => value is ResourceReferenceTerm { OwnedStorage562: ProcessTermSequence block }
            && block.Owner is ProcessTermHeap heap && heap.IsMagicBlock576(block);

    private bool IsMagicBlock576(ProcessTermSequence block)
    {
        lock (Gate)
            return magicReferences576.TryGetValue(block.Identity, out var owned) && ReferenceEquals(owned.Block, block) && owned.Kind == NativeOffheapKind.MagicReference;
    }

    internal ResourceReferenceTerm CreateMagicReference576(ResourceReferenceTerm source, ProcessTermConstruction construction)
    {
        if (source.ResourceKind == ReferenceResourceKind.PreparedBeam)
            return CreatePreparedMagic807(source, construction);
        if (source.ResourceKind == ReferenceResourceKind.Counters421)
            return CreateCountersMagic596(source, construction);
        if (source.ResourceKind == ReferenceResourceKind.BinarySearchPattern)
            return CreateBinaryMagic598(source, construction);
        if (source.ResourceKind == ReferenceResourceKind.Regex411)
            return CreateRegexMagic597(source, construction);
        if (source.ResourceKind == ReferenceResourceKind.Atomics413)
            return CreateAtomicsMagic586(source, construction);
        if (source.ResourceKind != ReferenceResourceKind.NativeResource524
            || !ReferenceEquals(source.Entry.Owner, runtime.ReferenceResources))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        NativeResourcePayload payload = source.Entry.Read<NativeResourcePayload>();
        NativeOffheapHeader node = AllocateNativeOffheapHeader576(
            source,
            payload,
            NativeOffheapKind.MagicReference,
            construction
        );
        try
        {
            var result = new ResourceReferenceTerm(source.Entry, node.Block);
            node.MagicTerm = result;
            construction.Publish(result);

            return result;
        }
        catch
        {
            RollbackNativeOffheapHeader576(node);
            throw;
        }
    }

    internal NativeOffheapHeader AllocateNativeOffheapHeader576(
        Term source,
        NativeResourcePayload payload,
        NativeOffheapKind kind,
        ProcessTermConstruction construction
    )
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (closing || !frames.Contains(construction.Frame517) || construction.Frame517.IsDisposed
            || !construction.Contains(source))
            throw new InvalidOperationException(MagicReferenceNames.MissingCustody);
        if (Storage(source) is { } existing && !ReferenceEquals(existing.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        bool validSource = kind switch
        {
            NativeOffheapKind.MagicReference => source is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.NativeResource524 },
            NativeOffheapKind.BinaryReference => source is BitString,
            _ => false
        };
        if (!validSource || !ReferenceEquals(payload.Runtime, runtime)
            || !ReferenceEquals(NativeResourceRoots.Direct524(source, runtime), payload))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        RequireReferencePlatform562();
        construction.PrepareMagicTracking576();
        magicReferences576.EnsureCapacity(checked(magicReferences576.Count + 1));
        magicAddresses576.EnsureCapacity(checked(magicAddresses576.Count + 1));
        NativeResourceRootLease? lease = payload.RetainRoot524();
        ProcessTermSequence? block = null;
        NativeOffheapHeader? owned = null;
        nint previous = magicOffHeap576;
        bool byIdentity = false, byAddress = false, linked = false;
        try
        {
            nint binary = payload.MagicBinaryPointer576();
            _ = payload.ReadMagicNumbers576(binary);
            if (binary == 0 || ((nuint)binary & (nuint)(IntPtr.Size - 1)) != 0
                || unchecked((uint)(nuint)binary) == OrdinaryReferenceNames.Marker)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            block = AllocateEncoded526([], [NativeOffheapNames.Header(kind)], [(nuint)binary, (nuint)previous]);
            nint address = CaptureRawAddress571(block, 0, NativeOffheapNames.Words).Address571;
            owned = new(
                this,
                block,
                payload,
                binary,
                address,
                kind,
                lease
            );
            magicReferences576.Add(block.Identity, owned);
            byIdentity = true;
            magicAddresses576.Add(address, owned);
            byAddress = true;
            construction.TrackMagic576(owned);
            magicOffHeap576 = address;
            linked = true;
            lease = null;

            return owned;
        }
        catch
        {
            if (linked)
                magicOffHeap576 = previous;
            if (byAddress)
                magicAddresses576.Remove(owned!.Address);
            if (byIdentity)
                magicReferences576.Remove(block!.Identity);
            if (block is not null)
                ReleaseRegisteredHeader526(block);
            if (owned is not null)
                owned.Release576(false);
            else
                lease?.Dispose();
            throw;
        }
    }

    internal nint ReadNativeOffheapAddress576(ProcessTermSequence block, NativeOffheapKind kind)
    {
        var node = RequireNativeOffheapHeader576(block, kind);
        block.PinAddress();

        return node.Address;
    }

    internal void RollbackNativeOffheapHeader576(NativeOffheapHeader node)
        => RollbackMagicReferences576([node]);

    private NativeOffheapHeader RequireMagicReference576(ProcessTermSequence block)
        => RequireNativeOffheapHeader576(block, NativeOffheapKind.MagicReference);

    internal NativeOffheapHeader RequireNativeOffheapHeader576(ProcessTermSequence block, NativeOffheapKind kind)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        // All reads, including the actual prefix dereference, follow this
        // owner/identity admission. No foreign slab range is ever inspected.
        if (!ReferenceEquals(block.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        if (!blocks.TryGetValue(block.Identity, out var live) || !ReferenceEquals(live, block)
            || !magicReferences576.TryGetValue(block.Identity, out var owned) || !ReferenceEquals(owned.Block, block))
            throw new ObjectDisposedException(nameof(ProcessTermSequence));
        bool external = ExternalIdentifierLayout.IsKind(kind);
        int dataWords = block.RawPayloadWords556 - (ExternalIdentifierLayout.HeadWords - ExternalIdentifierLayout.HeaderWords);
        nuint expected = external ? ExternalIdentifierLayout.Header(kind, dataWords) : NativeOffheapNames.Header(kind);
        if (owned.Kind != kind || block.Count != 0 || block.HeaderWords526 != NativeOffheapNames.HeaderWords
            || (external ? dataWords < 1 || dataWords > ExternalIdentifierLayout.MaximumDataWords
                || kind != NativeOffheapKind.ExternalReference && dataWords != NativeWordLayout.DoubleWords
                : block.RawPayloadWords556 != MagicReferenceNames.DataWords)
            || block.Slab.Cells.ReadHeader526(block.AllocationOffset526) != expected
            || ReadCheckedAddress(
                block,
                0,
                MagicReferenceNames.Words,
                publish: false
            ) != owned.Address)
            throw new InvalidOperationException(MagicReferenceNames.Invalid);
        nuint binary = block.Slab.Cells.ReadNumeric556(block.AllocationOffset526 + MagicReferenceNames.BinaryWord);
        if (binary != (nuint)owned.Binary || binary == 0 || (binary & (nuint)(IntPtr.Size - 1)) != 0
            || !external && unchecked((uint)binary) == OrdinaryReferenceNames.Marker)
            throw new InvalidOperationException(MagicReferenceNames.Invalid);
        if (external && (owned.ExternalNode is not { } node || node.Address != owned.Binary || node.Read().References < 1))
            throw new InvalidOperationException(ExternalIdentifierLayout.Invalid);
        nint next = (nint)block.Slab.Cells.ReadNumeric556(block.AllocationOffset526 + MagicReferenceNames.NextWord);
        if (next == owned.Address || next != 0 && !magicAddresses576.ContainsKey(next))
            throw new InvalidOperationException(MagicReferenceNames.Invalid);

        return owned;
    }

    private bool TryReadMagicWords576(ProcessTermSequence block, out IReadOnlyList<uint>? numbers)
    {
        numbers = null;
        if (!magicReferences576.TryGetValue(block.Identity, out var typed) || typed.Kind != NativeOffheapKind.MagicReference)
            return false;
        NativeOffheapHeader owned = RequireMagicReference576(block);
        numbers = owned.ReadNumbers586();

        return true;
    }

    internal NativeResourcePayload ReadMagicPayload576(ResourceReferenceTerm term, NativeResourcePayload expected)
    {
        lock (Gate)
        {
            if (term.OwnedStorage562 is not ProcessTermSequence block)
                throw new InvalidOperationException(MagicReferenceNames.Invalid);
            NativeOffheapHeader owned = RequireMagicReference576(block);
            if (!ReferenceEquals(owned.MagicTerm, term) || !ReferenceEquals(owned.Payload, expected))
                throw new InvalidOperationException(MagicReferenceNames.Invalid);

            return owned.Payload;
        }
    }

    private MagicReferenceSweep? PrepareMagicCollection576(HashSet<long> marked, bool major)
    {
        if (magicReferences576.Count == 0)
            return null;

        return PrepareMagicSweep576(node => !marked.Contains(node.Block.Identity)
            && (major || !oldBlocks508.Contains(node.Block.Identity)), false, marked);
    }

    internal void RollbackMagicReferences576(IReadOnlyList<NativeOffheapHeader> candidates)
    {
        lock (Gate)
        {
            var discarded = new HashSet<NativeOffheapHeader>(candidates.Where(node => !node.Published), ReferenceEqualityComparer.Instance);
            if (discarded.Count != 0)
                PrepareMagicSweep576(discarded.Contains, true, null)?.Commit576();
        }
    }

    private MagicReferenceSweep? PrepareMagicSweep576(
        Func<NativeOffheapHeader, bool> retire,
        bool rollback,
        HashSet<long>? marked
    )
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        var visited = new HashSet<nint>();
        var regular = new List<NativeOffheapHeader>();
        var writable = new List<NativeOffheapHeader>();
        var dead = new List<NativeOffheapHeader>();
        foreach (nint head in new[] { magicOffHeap576, writableOffHeap })
        {
            nint cursor = head;
            while (cursor != 0)
            {
                if (!visited.Add(cursor) || !magicAddresses576.TryGetValue(cursor, out var node))
                    throw new InvalidOperationException(MagicReferenceNames.Invalid);
                _ = RequireNativeOffheapHeader576(node.Block, node.Kind);
                nint next = (nint)node.Block.Slab.Cells.ReadNumeric556(node.Block.AllocationOffset526 + MagicReferenceNames.NextWord);
                if (retire(node))
                    dead.Add(node);
                else
                {
                    if (node.OrdinaryBinary?.IsWritable == true) writable.Add(node);
                    else regular.Add(node);
                    marked?.Add(node.Block.Identity);
                }
                cursor = next;
            }
        }
        if (visited.Count != magicReferences576.Count || visited.Count != magicAddresses576.Count)
            throw new InvalidOperationException(MagicReferenceNames.Invalid);
        NativeOffheapHeader[] alive = regular.Concat(writable).ToArray();
        var links = new nuint[alive.Length][];
        for (int index = 0; index < alive.Length; index++)
            links[index] = [(nuint)(index + 1 == regular.Count || index + 1 == alive.Length ? 0 : alive[index + 1].Address)];

        return new(
            this,
            dead.ToArray(),
            alive,
            links,
            rollback
        )
        { RegularCount = regular.Count };
    }

    internal void CommitMagicSweep576(
        NativeOffheapHeader[] dead,
        NativeOffheapHeader[] alive,
        nuint[][] links,
        bool rollback
    )
    {
        CommitMagicChains(
            dead,
            alive,
            links,
            rollback,
            alive.Length
        );
    }

    internal void CommitMagicChains(
        NativeOffheapHeader[] dead,
        NativeOffheapHeader[] alive,
        nuint[][] links,
        bool rollback,
        int regularCount
    )
    {
        // All pointer/chain validation and link arrays precede commit.
        // Lease retirement only schedules physical C destruction; no native
        // destructor is invoked inline while this heap gate is held.
        for (int index = 0; index < alive.Length; index++)
            alive[index].Block.Slab.Cells.WriteNumeric556(links[index], alive[index].Block.AllocationOffset526 + MagicReferenceNames.NextWord);
        magicOffHeap576 = regularCount == 0 ? 0 : alive[0].Address;
        writableOffHeap = regularCount == alive.Length ? 0 : alive[regularCount].Address;
        foreach (NativeOffheapHeader node in dead)
        {
            magicReferences576.Remove(node.Block.Identity);
            magicAddresses576.Remove(node.Address);
            node.Release576(!rollback);
            if (rollback)
                ReleaseRegisteredHeader526(node.Block);
        }
    }

    private void RetireMagicReferences576()
        => PrepareMagicSweep576(static _ => true, false, null)?.Commit576();
}
