using System.Runtime.InteropServices;

namespace Erlang;

internal sealed unsafe partial class NifNativeAllocationOwner
{
    private readonly object gate = new();
    private readonly Dictionary<nint, (nuint Size, NativeBlockCarrier? Carrier)> owned = new();
    private NativeBlockPool? blocks;
    private NifNativeAllocationSnapshot snapshot;
    private NifNativeAllocationDomain? domain;
    private long domainMembership;
    private bool domainEnded;

    internal int Count
    {
        get
        {
            lock (gate)
                return owned.Count;
        }
    }

    internal NifNativeAllocationSnapshot Snapshot
    {
        get
        {
            lock (gate)
                return snapshot;
        }
    }

    internal void JoinDomain(NifNativeAllocationDomain allocationDomain)
    {
        ArgumentNullException.ThrowIfNull(allocationDomain);
        lock (gate)
        {
            if (domainEnded)
                throw new InvalidOperationException(NifNativeAllocationDomainDiagnostics.ClosedMembership);
            if (domain is not null)
            {
                if (!ReferenceEquals(domain, allocationDomain))
                    throw new InvalidOperationException(NifNativeAllocationDomainDiagnostics.DifferentDomain);

                return;
            }
            if (snapshot != default)
                throw new InvalidOperationException(NifNativeAllocationDomainDiagnostics.ExistingAllocationHistory);
            long membership = allocationDomain.Join();
            try
            {
                allocationDomain.RegisterOwner528(membership, this);
            }
            catch
            {
                allocationDomain.EndMembership(membership, default);
                throw;
            }
            domain = allocationDomain;
            domainMembership = membership;
        }
    }

    internal bool TryEndDomainMembership()
    {
        lock (gate)
        {
            if (domain is null || domainEnded)
                return true;
            if (snapshot.Count != 0 || snapshot.RequestedBytes != 0 || snapshot.BackingRequestBytes != 0)
                return false;
            domain.EndMembership(domainMembership, snapshot);
            domainEnded = true;

            return true;
        }
    }

    // Sample the VM limit once under this owner's gate. Carriers never span
    // owners, so a concurrent scan cannot observe a retired range twice.
    private NativeBlockPool? DriverBlocks()
    {
        ulong limit = domain?.DriverThreshold?.Bytes ?? 0;
        if (limit == 0)
            return null;
        if (blocks is null)
            blocks = new NativeBlockPool(limit);
        else
            blocks.SetThreshold(limit);

        return blocks;
    }

    private nint Admit(
        NativeBlockPool? pool,
        nuint size,
        ulong backing,
        NifNativeAllocationMutation? pointers
    )
    {
        nint pointer = NativeBlockPool.Allocate(
            pool,
            backing,
            out var carrier,
            clear: false
        );
        try
        {
            owned.Add(pointer, (size, carrier));
            try
            {
                pointers?.Add528(pointer);
            }
            catch
            {
                owned.Remove(pointer);
                throw;
            }
        }
        catch
        {
            NativeBlockPool.Free(pointer, backing, carrier);
            throw;
        }

        return pointer;
    }

    internal nint Allocate(nuint size)
    {
        lock (gate)
        {
            ulong requested = size;
            ulong backing = BackingRequest(size);
            ulong requestedBytes = checked(snapshot.RequestedBytes + requested);
            ulong backingBytes = checked(snapshot.BackingRequestBytes + backing);
            var next = snapshot with
            {
                Count = checked(snapshot.Count + 1),
                RequestedBytes = requestedBytes,
                BackingRequestBytes = backingBytes,
                PeakRequestedBytes = Math.Max(snapshot.PeakRequestedBytes, requestedBytes),
                PeakBackingRequestBytes = Math.Max(snapshot.PeakBackingRequestBytes, backingBytes),
                AllocatedRequestedBytes = checked(snapshot.AllocatedRequestedBytes + requested),
                AllocatedBackingRequestBytes = checked(snapshot.AllocatedBackingRequestBytes + backing),
                SuccessfulAllocations = checked(snapshot.SuccessfulAllocations + 1)
            };
            owned.EnsureCapacity(checked(owned.Count + 1));
            using var change = domain?.BeginChange(domainMembership, snapshot, next);
            using var pointers = domain?.BeginPointerMutation528(domainMembership, this, 1);
            nint pointer = Admit(
                DriverBlocks(),
                size,
                backing,
                pointers
            );
            snapshot = next;
            change?.Commit();

            return pointer;
        }
    }

    // Byte histories settle the full old/new requested extent, including in-place resize.
    // Block admissions/disposals stay unchanged; these are not physical/ERTS API totals.
    internal nint Reallocate(nint pointer, nuint size)
    {
        if (pointer == 0)
            return Allocate(size);
        lock (gate)
        {
            RejectMutexAllocationMutation795(pointer);
            if (!owned.TryGetValue(pointer, out var old))
                throw new InvalidOperationException(NifNativeDiagnostics.ForeignAllocationReallocate);
            nuint previous = old.Size;
            ulong backing = BackingRequest(size);
            var next = snapshot with
            {
                RequestedBytes = checked(snapshot.RequestedBytes - (ulong)previous + (ulong)size),
                BackingRequestBytes = checked(snapshot.BackingRequestBytes - BackingRequest(previous) + backing),
                AllocatedRequestedBytes = checked(snapshot.AllocatedRequestedBytes + (ulong)size),
                ReleasedRequestedBytes = checked(snapshot.ReleasedRequestedBytes + (ulong)previous),
                AllocatedBackingRequestBytes = checked(snapshot.AllocatedBackingRequestBytes + backing),
                ReleasedBackingRequestBytes = checked(snapshot.ReleasedBackingRequestBytes + BackingRequest(previous))
            };
            next = next with
            {
                PeakRequestedBytes = Math.Max(snapshot.PeakRequestedBytes, next.RequestedBytes),
                PeakBackingRequestBytes = Math.Max(snapshot.PeakBackingRequestBytes, next.BackingRequestBytes)
            };
            owned.EnsureCapacity(checked(owned.Count + 1));
            using var change = domain?.BeginChange(domainMembership, snapshot, next);
            using var pointers = domain?.BeginPointerMutation528(domainMembership, this, 1);
            nint resized;
            if (DriverBlocks() is { } pool)
            {
                // Reserve both indexes and admit the replacement before touching
                // the old span. A failed allocation leaves the original usable.
                resized = Admit(
                    pool,
                    size,
                    backing,
                    pointers
                );
                NativeMemory.Copy((void*)pointer, (void*)resized, nuint.Min(previous, size));
                owned.Remove(pointer);
                pointers?.Remove528(pointer);
                NativeBlockPool.Free(pointer, BackingRequest(previous), old.Carrier);
            }
            else
            {
                // Before the first configuration every request is standalone.
                resized = (nint)NativeMemory.Realloc((void*)pointer, (nuint)backing);
                if (resized == 0)
                    return 0;
                if (resized == pointer)
                    owned[pointer] = (size, null);
                else
                {
                    owned.Add(resized, (size, null));
                    owned.Remove(pointer);
                    pointers?.Remove528(pointer);
                    pointers?.Add528(resized);
                }
            }
            snapshot = next;
            change?.Commit();

            return resized;
        }
    }

    internal void Free(nint pointer)
    {
        if (pointer == 0)
            return;
        lock (gate)
        {
            RejectMutexAllocationMutation795(pointer);
            if (!owned.TryGetValue(pointer, out var allocation))
                throw new InvalidOperationException(NifNativeDiagnostics.ForeignAllocationFree);
            nuint size = allocation.Size;
            var next = snapshot with
            {
                Count = checked(snapshot.Count - 1),
                RequestedBytes = checked(snapshot.RequestedBytes - (ulong)size),
                BackingRequestBytes = checked(snapshot.BackingRequestBytes - BackingRequest(size)),
                ReleasedRequestedBytes = checked(snapshot.ReleasedRequestedBytes + (ulong)size),
                ReleasedBackingRequestBytes = checked(snapshot.ReleasedBackingRequestBytes + BackingRequest(size)),
                ReleasedAllocations = checked(snapshot.ReleasedAllocations + 1)
            };
            using var change = domain?.BeginChange(domainMembership, snapshot, next);
            using var pointers = domain?.BeginPointerMutation528(domainMembership, this, 0);
            owned.Remove(pointer);
            pointers?.Remove528(pointer);
            NativeBlockPool.Free(pointer, BackingRequest(size), allocation.Carrier);
            snapshot = next;
            change?.Commit();
        }
    }

    internal void ReclaimAll()
    {
        lock (gate)
        {
            ReclaimMutexesUnderGate795();
            if (owned.Count == 0)
                return;
            var next = snapshot with
            {
                Count = 0,
                RequestedBytes = 0,
                BackingRequestBytes = 0,
                ReleasedRequestedBytes = checked(snapshot.ReleasedRequestedBytes + snapshot.RequestedBytes),
                ReleasedBackingRequestBytes = checked(snapshot.ReleasedBackingRequestBytes + snapshot.BackingRequestBytes),
                ReleasedAllocations = checked(snapshot.ReleasedAllocations + snapshot.Count)
            };
            using var change = domain?.BeginChange(domainMembership, snapshot, next);
            using var pointers = domain?.BeginPointerMutation528(domainMembership, this, 0);
            foreach (var (pointer, allocation) in owned)
            {
                pointers?.Remove528(pointer);
                NativeBlockPool.Free(pointer, BackingRequest(allocation.Size), allocation.Carrier);
            }
            owned.Clear();
            snapshot = next;
            change?.Commit();
        }
    }

    private static ulong BackingRequest(nuint size) => size == 0 ? NifNativeAllocationParameters.MinimumBackingRequestBytes : size;
}
