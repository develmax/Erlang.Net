namespace Erlang;

// One native header and payload per backing. A shared carrier allocates
// address space only. The backing and its leases still own the last free.
internal sealed unsafe partial class OrdinaryBinaryBacking : INativeWritableBinaryStorage, IDisposable
{
    private readonly object gate = new();
    private readonly ProcessRuntime runtime;
    private int capacity;
    private readonly OrdinaryBinaryAllocationTicket ticket;
    private nint allocation;
    private int producerClosed;
    private readonly TaskCompletionSource retired = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Retired => retired.Task;
    internal ProcessRuntime Runtime => runtime;

    private OrdinaryBinaryBacking(
        ProcessRuntime runtime,
        int capacity,
        nint allocation,
        OrdinaryBinaryAllocationTicket ticket
    )
    {
        this.ticket = ticket;
        this.runtime = runtime;
        this.capacity = capacity;
        this.allocation = allocation;
    }

    internal static OrdinaryBinaryBacking Capture(ProcessRuntime runtime, BinaryBacking source, OrdinaryBinaryAllocationTicket ticket)
    {
        nint selected = 0;
        try
        {
            if (!NativeWordLayout.Supported || sizeof(OrdinaryBinaryHeader) != 4 * NativeWordLayout.Bytes)
                throw new PlatformNotSupportedException(OrdinaryBinaryNames.Platform);
            if (!source.CanCaptureImmutableOrdinary)
                throw new InvalidOperationException(OrdinaryBinaryNames.Prepared);
            // Admission excludes every actual writable-origin producer. Do not
            // pin, revoke a writer, shrink spare capacity or snapshot mutability.
            // Immutable backing bytes/capacity cannot change via Append.

            byte[] bytes = source.Buffer;
            selected = AllocateBacking(runtime, bytes.Length);
            var header = (OrdinaryBinaryHeader*)selected;
            header->References = 1;
            header->OriginalSize = bytes.Length;
            bytes.AsSpan().CopyTo(new Span<byte>((byte*)selected + sizeof(OrdinaryBinaryHeader), bytes.Length));

            return new OrdinaryBinaryBacking(
                runtime,
                bytes.Length,
                selected,
                ticket
            );
        }
        catch
        {
            if (selected != 0) runtime.BinaryStorage.Release(selected);
            ticket.Complete();
            throw;
        }
    }

    private static nint AllocateBacking(ProcessRuntime runtime, int capacity)
        => runtime.BinaryStorage.Allocate(AllocatorGatherNames.BinaryType, checked((ulong)sizeof(OrdinaryBinaryHeader) + (ulong)capacity));

    internal nint BinaryPointer
    {
        get
        {
            lock (gate) return Require();
        }
    }

    // Allocates metadata only. This reservation is NOT native lifetime or
    // sharing authority: caller must hold existing physical source custody.
    internal OrdinaryBinaryLease ReserveLease() => new(this);

    internal OrdinaryBinaryLease Retain() => RetainReserved(ReserveLease());

    // Native ownership begins here, at the original observable copy point.
    // No new lease allocation, source pin, callback, H or M acquisition occurs.
    internal OrdinaryBinaryLease RetainReserved(OrdinaryBinaryLease lease)
    {
        if (!ReferenceEquals(lease.Owner, this))
            throw new InvalidOperationException(OrdinaryBinaryNames.Prepared);
        lock (gate)
        {
            var header = (OrdinaryBinaryHeader*)Require();
            header->References = checked(header->References + 1);
            if (!lease.TryAdmit())
            {
                header->References--;
                throw new ObjectDisposedException(nameof(OrdinaryBinaryLease));
            }
        }

        return lease;
    }

    internal void Release()
    {
        nint freed = 0;
        lock (gate)
        {
            var header = (OrdinaryBinaryHeader*)Require();
            if (--header->References == 0)
            {
                freed = allocation;
                allocation = 0;
            }
        }
        if (freed != 0)
        {
            runtime.BinaryStorage.Release(freed);
            retired.TrySetResult();
            ticket.Complete();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref producerClosed, 1) == 0) Release();
    }

    private nint Require()
    {
        if (allocation == 0) throw new ObjectDisposedException(nameof(OrdinaryBinaryBacking));
        var header = (OrdinaryBinaryHeader*)allocation;
        if ((header->Flags & ~NativeWritableBinaryLayout.WritableActive) != 0
            || header->Flags != 0 && (header->Flags & NativeWritableBinaryLayout.Writable) == 0
            || header->ApparentSize > (nuint)capacity || header->OriginalSize != capacity || header->References <= 0)
            throw new InvalidOperationException(OrdinaryBinaryNames.Invalid);

        return allocation;
    }

    internal BitString ExportPortable(BitString source)
    {
        PinWritable();
        using var lease = Retain();
        ResourceBitsRead read = source.CaptureResourceBits577();
        byte[] bytes = ((INativeBinaryStorage)this).Bytes524.ToArray();

        var portable = new BinaryBacking(bytes, true);
        if (source.OwnedStorage577 is ProcessTermSequence { Owner: ProcessTermHeap heap } origin)
            heap.RememberBinaryExport(portable, origin);

        return BitString.FromPersistentBacking416(portable, read.BitOffset, read.BitLength);
    }

    object INativeBinaryStorage.ResourceIdentity524 => this;
    nint INativeBinaryStorage.Pointer524
    {
        get
        {
            lock (gate) return Require() + sizeof(OrdinaryBinaryHeader);
        }
    }
    int INativeBinaryStorage.DataLength524 => capacity;
    long INativeBinaryStorage.AllocatedBytes524 => capacity;
    long INativeBinaryStorage.ReferencedBytes524 => capacity;
    ReadOnlySpan<byte> INativeBinaryStorage.Bytes524
    {
        get
        {
            lock (gate)
            {
                var header = (OrdinaryBinaryHeader*)Require();
                ReadOnlySpan<byte> native = new((byte*)header + sizeof(OrdinaryBinaryHeader), capacity);

                // Internal aligned readers may outlive this lock. A writable
                // buffer can move; this consumed ephemeral read snapshot is
                // copied FROM actual native bytes, never the storage authority.
                return (header->Flags & NativeWritableBinaryLayout.Writable) != 0 ? native.ToArray() : native;
            }
        }
    }

    // Bytes524 snapshots a writable allocation while holding its owner gate.
    // This short copy-read lease owns lifetime only; it never exports a pointer.
    IDisposable INativeWritableBinaryStorage.RetainCopyRead() => Retain();

    IDisposable INativeBinaryStorage.RetainRoot524()
    {
        PinWritable();

        return Retain();
    }
}
