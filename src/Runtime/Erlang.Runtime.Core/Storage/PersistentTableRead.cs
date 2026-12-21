using System.Buffers.Binary;

namespace Erlang;

internal sealed class PersistentTableRead(
    PersistentTable table,
    byte[] snapshot,
    PersistentArenaRead?[] leases
) : IDisposable
{
    private readonly object gate = new();
    private PersistentTable? owned = table;
    private byte[]? image = snapshot;
    private PersistentArenaRead?[]? areas = leases;

    internal TupleTerm? Find(Term key, ulong hash, CancellationToken cancellation)
        => FindSelected591(
            key,
            hash,
            cancellation,
            true,
            false
        );

    internal TupleTerm? FindSelected591(
        Term key,
        ulong hash,
        CancellationToken cancellation,
        bool admitResults = true,
        bool valueOnly = false
    )
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(owned is null, this);
            byte[] current = image!;
            int capacity = BinaryPrimitives.ReadInt32LittleEndian(current.AsSpan(PersistentTableNames.CapacityOffset));
            int slot = (int)(hash & (uint)(capacity - 1));
            for (int examined = 0; examined < capacity; examined++)
            {
                cancellation.ThrowIfCancellationRequested();
                int root = PersistentTable.RootIndex(current, slot);
                if (root == 0) return null;
                int offset = PersistentTableNames.HeaderBytes + slot * PersistentTableNames.SlotBytes;
                if (BinaryPrimitives.ReadUInt64LittleEndian(current.AsSpan(offset)) == hash)
                {
                    // Hash collisions and internal searches are not output
                    // boundaries. The read lease owns every raw backing here.
                    TupleTerm pair = Area(root).MaterializeSelected591(cancellation, admitResults: false);
                    if (pair.Items[0].Equals(key))
                        return admitResults ? Area(root).MaterializeSelected591(cancellation, valueOnly: valueOnly) : pair;
                }
                slot = (slot + 1) & (capacity - 1);
            }
            throw new InvalidDataException(PersistentTableNames.Invalid);
        }
    }

    internal TupleTerm[] Pairs(CancellationToken cancellation)
        => AtomicsHostAggregate.Publish(transaction => PairsSelected594(cancellation, transaction));

    internal TupleTerm[] PairsSelected594(CancellationToken cancellation, AtomicsHostCopyTransaction transaction)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(owned is null, this);
            byte[] current = image!;
            int capacity = BinaryPrimitives.ReadInt32LittleEndian(current.AsSpan(PersistentTableNames.CapacityOffset));
            var result = new List<TupleTerm>();
            for (int slot = 0; slot < capacity; slot++)
            {
                cancellation.ThrowIfCancellationRequested();
                int root = PersistentTable.RootIndex(current, slot);
                if (root != 0) result.Add(Area(root).MaterializeSelected594(
                    cancellation,
                    true,
                    false,
                    transaction
                ));
            }

            return result.ToArray();
        }
    }

    private PersistentArenaRead Area(int root)
    {
        if ((uint)(root - 1) >= (uint)areas!.Length || areas[root - 1] is not { } lease)
            throw new InvalidDataException(PersistentTableNames.Invalid);

        return lease;
    }

    internal void CaptureNodeDistReferences(NodeDistReferenceSnapshot snapshot)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(owned is null, this);
            foreach (var area in areas!) area?.CaptureNodeDistReferences(snapshot);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            var old = owned;
            if (old is null) return;
            owned = null;
            image = null;
            var retired = areas!;
            areas = null;
            try
            {
                foreach (var lease in retired) lease?.Dispose();
            }
            finally
            {
                old.DangerousRelease();
            }
        }
    }
}
