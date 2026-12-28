namespace Erlang;

internal sealed partial class RuntimeEtsStoredObject
{
    // Staged rows belong to one insertion and have no readers. Only the copied
    // column storage is shared. Every row keeps its own custody and key indexes.
    internal static void PackStagedRows(
        IReadOnlyList<RuntimeEtsStoredObject> rows,
        ulong threshold,
        bool compressed,
        CancellationToken cancellation
    )
    {
        if (rows.Count < 2)
            return;
        int first = 0;
        long bytes = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            long size = rows[i].payload!.CarrierBytes;
            bool separate = (ulong)size >= threshold || size > RuntimeEtsCarrierParameters.MaximumCarrierBytes;
            if (separate || bytes + size > RuntimeEtsCarrierParameters.MaximumCarrierBytes)
            {
                Pack(first, i, checked((int)bytes));
                first = separate ? i + 1 : i;
                bytes = 0;
            }
            if (!separate)
                bytes += size;
        }
        Pack(first, rows.Count, checked((int)bytes));

        void Pack(int start, int end, int size)
        {
            if (end - start < 2)
                return;
            Array carrier = RuntimeEtsStoredPayload.AllocateCarrier(size, compressed);
            int offset = 0;
            for (int i = start; i < end; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                offset = rows[i].payload!.MoveTo(carrier, offset);
            }
            if (offset != carrier.Length)
                throw new InvalidOperationException();
        }
    }
}
