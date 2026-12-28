namespace Erlang;

internal sealed unsafe partial class AtomicsArray
{
    private readonly TaskCompletionSource retired586 = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Retired586 => retired586.Task;
    private RuntimeAtomicsOwner? backingOwner586;
    private ProcessRuntime? backingRuntime586;
    private long producers586, guestRoots586, hostRoots586;
    private bool ownershipStarted586, retirementScheduled586, identityBound586;

    internal ProcessRuntime Runtime586
    {
        get
        {
            lock (gate) return backingRuntime586 ?? throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
        }
    }

    internal void BindOwner586(RuntimeAtomicsOwner owner, ProcessRuntime runtime)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed || freed, this);
            if (backingOwner586 is not null && (!ReferenceEquals(backingOwner586, owner) || !ReferenceEquals(backingRuntime586, runtime)))
                throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
            backingOwner586 = owner;
            backingRuntime586 = runtime;
        }
    }

    internal AtomicsBackingLease RetainBacking586(AtomicsLeaseKind kind)
    {
        // Allocate lease before committing any counter/native-prefix mutation.
        var lease = new AtomicsBackingLease(this, kind);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed || freed || retirementScheduled586, AtomicsOwnershipNames.Retired);
            if (backingOwner586 is null) throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
            long producer = producers586, guest = guestRoots586, host = hostRoots586;
            switch (kind)
            {
                case AtomicsLeaseKind.Producer: producer = checked(producer + 1); break;
                case AtomicsLeaseKind.Guest: guest = checked(guest + 1); break;
                case AtomicsLeaseKind.Host: host = checked(host + 1); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            long physicalRefs = checked(guest + host);
            nint nativeRefs = checked((nint)physicalRefs);
            producers586 = producer;
            guestRoots586 = guest;
            hostRoots586 = host;
            ownershipStarted586 = true;
            Header->ReferenceCount = nativeRefs;
        }

        return lease;
    }

    internal void ReleaseBacking586(AtomicsLeaseKind kind)
    {
        RuntimeAtomicsOwner? retire;
        lock (gate)
        {
            switch (kind)
            {
                case AtomicsLeaseKind.Producer:
                    if (producers586 == 0) throw new InvalidOperationException(AtomicsOwnershipNames.Underflow);
                    producers586--; break;
                case AtomicsLeaseKind.Guest:
                    if (guestRoots586 == 0) throw new InvalidOperationException(AtomicsOwnershipNames.Underflow);
                    guestRoots586--; break;
                case AtomicsLeaseKind.Host:
                    if (hostRoots586 == 0) throw new InvalidOperationException(AtomicsOwnershipNames.Underflow);
                    hostRoots586--; break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            if (memory != 0) Header->ReferenceCount = checked((nint)(guestRoots586 + hostRoots586));
            Monitor.PulseAll(gate);
            retire = ScheduleIfUnowned586();
        }
        // PARENT OWNER SEAM: enqueue only. Never inline Retire/Close while the
        // releasing caller may hold a process heap gate. Queue failure retains
        // the allocation and must be recorded by the owner's final join.
        retire?.EnqueueRetirement586(this);
    }

    private RuntimeAtomicsOwner? ScheduleIfUnowned586()
    {
        if (!ownershipStarted586 || retirementScheduled586 || closed || freed
            || active != 0 || producers586 != 0 || guestRoots586 != 0 || hostRoots586 != 0)
            return null;
        retirementScheduled586 = true;

        return backingOwner586;
    }

    internal nint ReadMagicBinary586(AtomicsBackingLease lease)
    {
        lock (gate)
        {
            RequireBackingRead586(lease);

            return memory;
        }
    }

    internal NativeBinaryInfoRow ReadMagicInfo(AtomicsBackingLease lease)
    {
        lock (gate)
        {
            RequireBackingRead586(lease);

            return new((ulong)(nuint)memory, (ulong)Header->OriginalSize, Header->ReferenceCount);
        }
    }

    internal IReadOnlyList<uint> ReadMagicNumbers586(AtomicsBackingLease lease)
    {
        lock (gate)
        {
            RequireBackingRead586(lease);
            if (!identityBound586) throw new InvalidOperationException(AtomicsOwnershipNames.Identity);

            return Array.AsReadOnly(new uint[] { Header->Reference0, Header->Reference1, Header->Reference2 });
        }
    }

    private void RequireBackingRead586(AtomicsBackingLease lease)
    {
        if (!ReferenceEquals(lease.Value, this)) throw new InvalidOperationException(AtomicsOwnershipNames.Foreign);
        ObjectDisposedException.ThrowIf(closed || freed || memory == 0, AtomicsOwnershipNames.Retired);
        if (Header->Flags != NativeResourceMagic.Magic || Header->Destructor != DestructorAddress
            || Header->AllocationKind != AtomicsNames.AllocationKind
            || Header->OriginalSize != (nuint)(AllocatedBytes - AtomicsOwnershipNames.BinaryPrefixBytes)
            || Header->ApparentSize != (nuint)(AllocatedBytes - AtomicsOwnershipNames.DataOffsetBytes)
            || Header->ReferenceCount != checked(guestRoots586 + hostRoots586))
            throw new InvalidOperationException(AtomicsOwnershipNames.InvalidPrefix);
    }

    // Parent calls after actual physical Close outside owner/array/table gates.
    internal void ForgetReference586() => backingRuntime586?.ReferenceResources.ForgetAtomics586(this);
}
