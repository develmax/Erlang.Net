using System.Runtime.InteropServices;
namespace Erlang;

internal sealed unsafe partial class AtomicsArray
{
    private readonly object gate = new();
    private readonly NativeBlockCarrier? carrier;
    private readonly int carrierOffset;
    private nint memory;
    private int active;
    private bool closed;
    private bool freed;
    private Exception? closeFailure;
    internal ulong AllocatedBytes { get; }
    private static nint DestructorAddress => (nint)(delegate* unmanaged<nint, int>)&Destroy;

    internal AtomicsArray(ulong length, bool signed) : this(length, signed, null)
    {
    }

    internal AtomicsArray(ulong length, bool signed, NativeBlockPool? blocks)
    {
        if (!NativeWordLayout.Supported) throw new PlatformNotSupportedException(AtomicsNames.Architecture);
        // Source rejects counts exceeding UWord/atomic size. Also reject overflow of our actual owned region.
        if (length > (ulong.MaxValue - (ulong)sizeof(AtomicsMagicHeader)) / sizeof(long)
            || length > ((ulong)nint.MaxValue - (ulong)sizeof(AtomicsMagicHeader)) / sizeof(long))
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        AllocatedBytes = checked((ulong)sizeof(AtomicsMagicHeader) + length * sizeof(long));
        void* pointer = (void*)NativeBlockPool.Allocate(blocks, AllocatedBytes, out carrier);
        memory = (nint)pointer;
        carrierOffset = carrier?.Offset(memory) ?? 0;
        var header = (AtomicsMagicHeader*)pointer;
        header->Flags = NativeResourceMagic.Magic;
        header->ApparentSize = checked((nuint)(AllocatedBytes - (ulong)NativeMagicLayout.AlignedDataOffset));
        header->OriginalSize = checked((nuint)(AllocatedBytes - (ulong)NativeMagicLayout.BinaryDataOffset));
        // Pinned create_magic_binary starts at zero. Actual process-header
        // roots are committed only by the parent shared-header adapter; never invent one.
        header->ReferenceCount = 0;
        header->Destructor = DestructorAddress;
        header->AllocationKind = AtomicsNames.AllocationKind;
        header->IsSigned = signed ? 1 : 0;
        header->Length = length;
    }

    internal void BindIdentity(IReadOnlyList<uint> words)
    {
        if (words.Count != AtomicsNames.ReferenceWords) throw new InvalidOperationException(AtomicsNames.Identity);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            var header = (AtomicsMagicHeader*)memory;
            header->Reference0 = words[0];
            header->Reference1 = words[1];
            header->Reference2 = words[2];
            identityBound586 = true;
        }
    }

    internal AtomicsArrayLease? Acquire()
    {
        lock (gate)
        {
            if (closed || retirementScheduled586) return null;
            var header = (AtomicsMagicHeader*)memory;
            if (header->Flags != NativeResourceMagic.Magic || header->Destructor != DestructorAddress
                || header->AllocationKind != AtomicsNames.AllocationKind
                || header->OriginalSize != (nuint)(AllocatedBytes - AtomicsOwnershipNames.BinaryPrefixBytes)
                || header->ApparentSize != (nuint)(AllocatedBytes - AtomicsOwnershipNames.DataOffsetBytes))
                throw new InvalidOperationException(AtomicsNames.Destructor);
            var lease = new AtomicsArrayLease(this);
            active = checked(active + 1);

            return lease;
        }
    }

    internal void Release()
    {
        RuntimeAtomicsOwner? retire;
        lock (gate)
        {
            if (--active < 0) throw new InvalidOperationException(AtomicsNames.Underflow);
            if (active == 0) Monitor.PulseAll(gate);
            retire = ScheduleIfUnowned586();
        }
        retire?.EnqueueRetirement586(this);
    }

    // Only an actual array lease may use this pointer. Close waits those leases before destroying it.
    private AtomicsMagicHeader* Header => (AtomicsMagicHeader*)memory;
    internal bool Signed => Header->IsSigned != 0;
    internal ulong Length => Header->Length;
    // Caller must hold the existing real AtomicsArrayLease.
    internal ulong OriginalSize585 => checked((ulong)Header->OriginalSize);


    internal ref long Cell(ulong index) => ref *(long*)((byte*)memory + sizeof(AtomicsMagicHeader) + checked((nint)(index * sizeof(long))));

    internal void Close()
    {
        nint retired;
        lock (gate)
        {
            if (closed)
            {
                while (!freed) Monitor.Wait(gate);
                if (closeFailure is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(closeFailure).Throw();

                return;
            }
            closed = true;
            // Parent P1 calls physical Close OUTSIDE Runtime.gate, after
            // process heaps retire. Active pins/provisional producers and real
            // guest headers must drain; ordinary host handles are invalidated
            // by explicit VM close as before, not by guest GC.
            while (active != 0 || producers586 != 0 || guestRoots586 != 0) Monitor.Wait(gate);
            retired = memory;
            memory = 0;
        }
        Exception? failure = null;
        try
        {
            if (retired != 0)
            {
                var destructor = (delegate* unmanaged<nint, int>)((AtomicsMagicHeader*)retired)->Destructor;
                try
                {
                    if (destructor(retired) != 1) throw new InvalidOperationException(AtomicsNames.Destructor);
                }
                finally
                {
                    ReleaseNativeWindow434((void*)retired);
                }
            }
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            lock (gate)
            {
                closeFailure = failure;
                freed = true;
                Monitor.PulseAll(gate);
            }
            if (failure is null) retired586.TrySetResult();
            else retired586.TrySetException(failure);
        }
    }

    [UnmanagedCallersOnly]
    private static int Destroy(nint unused) => 1;
}
