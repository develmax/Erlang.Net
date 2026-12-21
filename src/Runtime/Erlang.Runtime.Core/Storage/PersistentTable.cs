using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Erlang;

internal sealed unsafe class PersistentTable : SafeHandle
{
    private readonly object gate = new();
    // Only owner/lease metadata: no keys, values, hashes or bucket occupancy here.
    private PersistentPairArena[]? roots;
    private bool retired;
    private readonly PersistentArenaAccounting accounting;
    private long allocated;
    internal int RequestedBytes { get; }
    internal long AllocatedBytes => Interlocked.Read(ref allocated);
    public override bool IsInvalid => handle == 0;

    private PersistentTable(byte[] bytes, PersistentPairArena[] roots, PersistentArenaAccounting accounting) : base(0, true)
    {
        this.accounting = accounting;
        this.roots = roots;
        RequestedBytes = bytes.Length;
        SetHandle(accounting.Allocate(PersistentAllocationKind.Table, RequestedBytes));
        try
        {
            Marshal.Copy(
                bytes,
                0,
                handle,
                bytes.Length
            );
            allocated = bytes.Length;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal static PersistentTable Create(
        int capacity,
        IEnumerable<PersistentTableEntry> entries,
        bool preserveSlots = false,
        PersistentArenaAccounting? accounting = null
    )
    {
        PersistentTableEntry[] pending = entries.ToArray();
        if (capacity < PersistentTableNames.InitialCapacity || (capacity & (capacity - 1)) != 0
            || pending.Length >= capacity) throw new InvalidDataException(PersistentTableNames.Invalid);
        var bytes = new byte[checked(PersistentTableNames.HeaderBytes + capacity * PersistentTableNames.SlotBytes)];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, PersistentTableNames.Magic);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(PersistentTableNames.ExtentOffset), bytes.LongLength);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(PersistentTableNames.CapacityOffset), capacity);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(PersistentTableNames.CountOffset), pending.Length);
        var owners = new PersistentPairArena[pending.Length];
        var unique = new HashSet<PersistentPairArena>(ReferenceEqualityComparer.Instance);
        long active = 0;
        for (int index = 0; index < pending.Length; index++)
        {
            PersistentTableEntry entry = pending[index];
            if (!unique.Add(entry.Area)) throw new InvalidDataException(PersistentTableNames.Invalid);
            owners[index] = entry.Area;
            active = checked(active + entry.Area.RequestedBytes);
            int slot = preserveSlots && entry.Slot >= 0 ? entry.Slot : (int)(entry.Hash & (uint)(capacity - 1));
            if ((uint)slot >= (uint)capacity) throw new InvalidDataException(PersistentTableNames.Invalid);
            if (preserveSlots && entry.Slot >= 0 && RootIndex(bytes, slot) != 0)
                throw new InvalidDataException(PersistentTableNames.Invalid);
            while (RootIndex(bytes, slot) != 0) slot = (slot + 1) & (capacity - 1);
            int offset = PersistentTableNames.HeaderBytes + slot * PersistentTableNames.SlotBytes;
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), entry.Hash);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset + sizeof(ulong)), index + 1);
        }
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(PersistentTableNames.ActivePairBytesOffset), active);

        return new(bytes, owners, accounting ?? new());
    }

    internal PersistentArenaInfo Info()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retired, this);
            var bytes = new byte[PersistentTableNames.HeaderBytes];
            Marshal.Copy(
                handle,
                bytes,
                0,
                bytes.Length
            );
            long extent = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(PersistentTableNames.ExtentOffset));

            return new(
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PersistentTableNames.CountOffset)),
                checked(extent + BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(PersistentTableNames.ActivePairBytesOffset))),
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PersistentTableNames.CapacityOffset)),
                extent,
                BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(PersistentTableNames.ActivePairBytesOffset))
            );
        }
    }

    internal PersistentTableEntry[] Entries()
    {
        lock (gate)
        {
            byte[] bytes = Copy();
            var current = roots!;
            var result = new List<PersistentTableEntry>(current.Length);
            int capacity = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PersistentTableNames.CapacityOffset));
            for (int slot = 0; slot < capacity; slot++)
            {
                int root = RootIndex(bytes, slot);
                if (root != 0)
                {
                    if ((uint)(root - 1) >= (uint)current.Length) throw new InvalidDataException(PersistentTableNames.Invalid);
                    int offset = PersistentTableNames.HeaderBytes + slot * PersistentTableNames.SlotBytes;
                    result.Add(new(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset)), current[root - 1], slot));
                }
            }

            return result.ToArray();
        }
    }

    // Caller serializes acquisition against pair retirement with its store gate.
    internal PersistentTableRead AcquireRead()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retired, this);
            bool retained = false;
            DangerousAddRef(ref retained);
            PersistentArenaRead?[]? leases = null;
            try
            {
                var current = roots!;
                leases = new PersistentArenaRead?[current.Length];
                for (int index = 0; index < current.Length; index++) leases[index] = current[index].AcquireRead();

                return new(this, Copy(), leases);
            }
            catch
            {
                if (leases is not null) foreach (var lease in leases) lease?.Dispose();
                if (retained) DangerousRelease();
                throw;
            }
        }
    }

    internal IReadOnlyList<PersistentPairArena> AreaOwnersForRetirement()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retired, this);

            return roots!;
        }
    }

    internal static int RootIndex(byte[] image, int slot)
        => BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(
            checked(PersistentTableNames.HeaderBytes + slot * PersistentTableNames.SlotBytes + sizeof(ulong))));

    private byte[] Copy()
    {
        ObjectDisposedException.ThrowIf(retired, this);
        var bytes = new byte[RequestedBytes];
        Marshal.Copy(
            handle,
            bytes,
            0,
            bytes.Length
        );

        return bytes;
    }

    internal void Retire()
    {
        lock (gate)
        {
            if (retired) return;
            retired = true;
            Dispose();
        }
    }

    protected override bool ReleaseHandle()
    {
        // Store publication, not a table-version destructor, owns pair retirement.
        Interlocked.Exchange(ref roots, null);
        try
        {
            accounting.Free(PersistentAllocationKind.Table, handle, RequestedBytes);
        }
        catch (Exception failure)
        {
            accounting.ReportReleaseFailure(failure);
        }
        Interlocked.Exchange(ref allocated, 0);

        return true;
    }
}
