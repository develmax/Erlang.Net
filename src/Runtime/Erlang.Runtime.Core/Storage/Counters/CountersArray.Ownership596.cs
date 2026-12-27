namespace Erlang;

internal sealed unsafe partial class CountersArray
{
    private readonly TaskCompletionSource retired596 = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Retired596 => retired596.Task;
    private RuntimeCountersOwner? backingOwner596;
    private ProcessRuntime? backingRuntime596;
    private long producers596, guestRoots596, hostRoots596;
    private bool ownershipStarted596, retirementScheduled596, identityBound596;

    internal ProcessRuntime Runtime596
    {
        get
        {
            lock (gate) return backingRuntime596 ?? throw new InvalidOperationException(CountersOwnershipNames.Foreign);
        }
    }

    internal void BindOwner596(RuntimeCountersOwner owner, ProcessRuntime runtime)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed || freed, this);
            if (backingOwner596 is not null && (!ReferenceEquals(backingOwner596, owner) || !ReferenceEquals(backingRuntime596, runtime)))
                throw new InvalidOperationException(CountersOwnershipNames.Foreign);
            backingOwner596 = owner;
            backingRuntime596 = runtime;
        }
    }

    internal CountersBackingLease RetainBacking596(CountersLeaseKind kind)
    {
        // Allocate lease before committing any counter/native-prefix mutation.
        var lease = new CountersBackingLease(this, kind);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed || freed || retirementScheduled596, CountersOwnershipNames.Retired);
            if (backingOwner596 is null) throw new InvalidOperationException(CountersOwnershipNames.Foreign);
            long producer = producers596, guest = guestRoots596, host = hostRoots596;
            switch (kind)
            {
                case CountersLeaseKind.Producer: producer = checked(producer + 1); break;
                case CountersLeaseKind.Guest: guest = checked(guest + 1); break;
                case CountersLeaseKind.Host: host = checked(host + 1); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            long physicalRefs = checked(guest + host);
            nint nativeRefs = checked((nint)physicalRefs);
            producers596 = producer;
            guestRoots596 = guest;
            hostRoots596 = host;
            ownershipStarted596 = true;
            Header->ReferenceCount = nativeRefs;
        }

        return lease;
    }

    internal void ReleaseBacking596(CountersLeaseKind kind)
    {
        RuntimeCountersOwner? retire;
        lock (gate)
        {
            switch (kind)
            {
                case CountersLeaseKind.Producer:
                    if (producers596 == 0) throw new InvalidOperationException(CountersOwnershipNames.Underflow);
                    producers596--; break;
                case CountersLeaseKind.Guest:
                    if (guestRoots596 == 0) throw new InvalidOperationException(CountersOwnershipNames.Underflow);
                    guestRoots596--; break;
                case CountersLeaseKind.Host:
                    if (hostRoots596 == 0) throw new InvalidOperationException(CountersOwnershipNames.Underflow);
                    hostRoots596--; break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            if (memory != 0) Header->ReferenceCount = checked((nint)(guestRoots596 + hostRoots596));
            Monitor.PulseAll(gate);
            retire = ScheduleIfUnowned596();
        }
        // PARENT OWNER SEAM: enqueue only. Never inline Retire/Close while the
        // releasing caller may hold a process heap gate. Queue failure retains
        // the allocation and must be recorded by the owner's final join.
        retire?.EnqueueRetirement596(this);
    }

    private RuntimeCountersOwner? ScheduleIfUnowned596()
    {
        if (!ownershipStarted596 || retirementScheduled596 || closed || freed
            || active != 0 || producers596 != 0 || guestRoots596 != 0 || hostRoots596 != 0)
            return null;
        retirementScheduled596 = true;

        return backingOwner596;
    }

    internal nint ReadMagicBinary596(CountersBackingLease lease)
    {
        lock (gate)
        {
            RequireBackingRead596(lease);

            return memory;
        }
    }

    internal NativeBinaryInfoRow ReadMagicInfo(CountersBackingLease lease)
    {
        lock (gate)
        {
            RequireBackingRead596(lease);

            return new((ulong)(nuint)memory, (ulong)Header->OriginalSize, Header->ReferenceCount);
        }
    }

    internal IReadOnlyList<uint> ReadMagicNumbers596(CountersBackingLease lease)
    {
        lock (gate)
        {
            RequireBackingRead596(lease);
            if (!identityBound596) throw new InvalidOperationException(CountersOwnershipNames.Identity);

            return Array.AsReadOnly(new uint[] { Header->Reference0, Header->Reference1, Header->Reference2 });
        }
    }

    private void RequireBackingRead596(CountersBackingLease lease)
    {
        if (!ReferenceEquals(lease.Value, this)) throw new InvalidOperationException(CountersOwnershipNames.Foreign);
        ObjectDisposedException.ThrowIf(closed || freed || memory == 0, CountersOwnershipNames.Retired);
        if (Header->Flags != NativeResourceMagic.Magic || Header->Destructor != DestructorAddress
            || Header->AllocationKind != CountersNames.AllocationKind
            || Header->OriginalSize != (nuint)(AllocatedBytes - CountersOwnershipNames.BinaryPrefixBytes)
            || Header->ApparentSize != (nuint)(AllocatedBytes - CountersOwnershipNames.DataOffsetBytes)
            || Header->ReferenceCount != checked(guestRoots596 + hostRoots596))
            throw new InvalidOperationException(CountersOwnershipNames.InvalidPrefix);
    }

    // Parent calls after actual physical Close outside owner/array/table gates.
    internal void ForgetReference596() => backingRuntime596?.ReferenceResources.ForgetCounters596(this);
}
