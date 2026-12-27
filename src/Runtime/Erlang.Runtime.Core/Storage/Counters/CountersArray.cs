using System.Runtime.InteropServices;
namespace Erlang;

internal sealed unsafe partial class CountersArray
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

    private readonly int lanes;

    internal CountersArray(ulong length, int lanes) : this(length, lanes, null)
    {
    }

    internal CountersArray(ulong length, int lanes, NativeBlockPool? blocks)
    {
        if (!NativeWordLayout.Supported) throw new PlatformNotSupportedException(CountersNames.Architecture);
        if (lanes < 1) throw new ArgumentOutOfRangeException(nameof(lanes));
        ulong copies = checked((ulong)lanes + 1);
        if (length > ulong.MaxValue / (sizeof(long) * 2 * copies))
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        ulong lines = checked(copies * ((length + CountersNames.CellsPerLine - 1) / CountersNames.CellsPerLine));
        ulong cellsBytes = checked(lines * CountersNames.CacheLineBytes);
        if (cellsBytes > (ulong)nint.MaxValue - (ulong)sizeof(CountersMagicHeader))
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        AllocatedBytes = checked((ulong)sizeof(CountersMagicHeader) + cellsBytes);
        void* pointer = (void*)NativeBlockPool.Allocate(
            blocks,
            AllocatedBytes,
            out carrier,
            counters: true
        );
        this.lanes = lanes;
        memory = (nint)pointer;
        carrierOffset = carrier?.Offset(memory) ?? 0;
        var header = (CountersMagicHeader*)pointer;
        header->Flags = NativeResourceMagic.Magic;
        header->ApparentSize = checked((nuint)(AllocatedBytes - CountersLayoutNames.MagicDataOffset));
        header->OriginalSize = checked((nuint)(AllocatedBytes - CountersLayoutNames.BinaryPrefixBytes));
        // Producer is provisional; actual guest headers/host carriers own the refcount.
        header->ReferenceCount = 0;
        header->Destructor = DestructorAddress;
        header->AllocationKind = CountersNames.AllocationKind;
        header->Length = length;
#if DEBUG
        header->CacheLineCount591 = lines;
#endif
    }

    internal void BindIdentity(IReadOnlyList<uint> words)
    {
        if (words.Count != CountersNames.ReferenceWords) throw new InvalidOperationException(CountersNames.Identity);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            var header = (CountersMagicHeader*)memory;
            header->Reference0 = words[0];
            header->Reference1 = words[1];
            header->Reference2 = words[2];
            identityBound596 = true;
        }
    }

    internal CountersArrayLease? Acquire()
    {
        lock (gate)
        {
            if (closed || retirementScheduled596) return null;
            var header = (CountersMagicHeader*)memory;
            if (header->Flags != NativeResourceMagic.Magic || header->Destructor != DestructorAddress
                || header->AllocationKind != CountersNames.AllocationKind
                || header->OriginalSize != (nuint)(AllocatedBytes - CountersLayoutNames.BinaryPrefixBytes)
                || header->ApparentSize != (nuint)(AllocatedBytes - CountersLayoutNames.MagicDataOffset))
                throw new InvalidOperationException(CountersNames.Destructor);
            var lease = new CountersArrayLease(this);
            active = checked(active + 1);

            return lease;
        }
    }

    internal void Release()
    {
        RuntimeCountersOwner? retire;
        lock (gate)
        {
            if (--active < 0) throw new InvalidOperationException(CountersNames.Underflow);
            if (active == 0) Monitor.PulseAll(gate);
            retire = ScheduleIfUnowned596();
        }
        retire?.EnqueueRetirement596(this);
    }

    // Only an actual array lease may use this pointer. Close waits those leases before destroying it.
    private CountersMagicHeader* Header => (CountersMagicHeader*)memory;
    internal ulong Length => Header->Length;
    // An actual array lease is required, as for Length and Cell.
    internal ulong OriginalSize591 => checked((ulong)Header->OriginalSize);

    internal int Lanes => lanes;

    internal ref long Cell(ulong index, int lane)
    {
        if ((uint)lane > (uint)lanes) throw new ArgumentOutOfRangeException(nameof(lane));
        ulong line = checked((index / CountersNames.CellsPerLine) * ((ulong)lanes + 1) + (uint)lane);
        ulong offset = checked(line * CountersNames.CacheLineBytes + (index % CountersNames.CellsPerLine) * sizeof(long));

        return ref *(long*)((byte*)memory + sizeof(CountersMagicHeader) + checked((nint)offset));
    }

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
            // VM physical close follows root retirement, outside Runtime.gate.
            while (active != 0 || producers596 != 0 || guestRoots596 != 0) Monitor.Wait(gate);
            retired = memory;
            memory = 0;
        }
        Exception? failure = null;
        try
        {
            if (retired != 0)
            {
                var destructor = (delegate* unmanaged<nint, int>)((CountersMagicHeader*)retired)->Destructor;
                try
                {
                    if (destructor(retired) != 1) throw new InvalidOperationException(CountersNames.Destructor);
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
            if (failure is null) retired596.TrySetResult();
            else retired596.TrySetException(failure);
        }
    }

    [UnmanagedCallersOnly]
    private static int Destroy(nint unused) => 1;
}
