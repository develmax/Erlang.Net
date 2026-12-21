namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal Term CreateHamtBitmap785(
        PreparedHamtBitmap prepared,
        ProcessTermConstruction construction,
        Term[] copiedChildren,
        PreparedHamtBitmapUse admission
    )
    {
        if (!admission.IsFor(prepared) || !ReferenceEquals(prepared.Runtime, runtime))
            throw new InvalidOperationException(OwnedMapPayloadNames.PreparationRequired);
        Term[] cells = (Term[])copiedChildren.Clone();
        if (cells.Length != prepared.Children.Length)
            throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
        lock (Gate)
        {
            if (closing || !frames.Contains(construction.Frame517) || construction.Frame517.IsDisposed)
                throw new ObjectDisposedException(OwnedMapPayloadNames.ConstructionRequired);
            foreach (Term child in cells)
                if (!construction.Contains(child))
                    throw new InvalidOperationException(ProcessTermConstructionNames.UnadmittedChild);
            var allocated = new List<ProcessTermSequence>();
            try
            {
                var payload = AllocateMap517(cells,
                    new(
                        OwnedMapHeaderKind.HamtBitmap,
                        cells.Length,
                        prepared.PairCount,
                        prepared.Source.Bitmap
                    ),
                    allocated);
                var value = new HamtBitmapTerm(
                    prepared.Source.Domain,
                    prepared.Source.Ownership,
                    prepared.Source.Bitmap,
                    payload
                );
                construction.Publish(value);

                return value;
            }
            catch
            {
                foreach (ProcessTermSequence payload in allocated)
                {
                    ReleaseAllocation519(payload.Slab, payload.AllocationOffset526, payload.AllocationWords526);
                    blocks.Remove(payload.Identity);
                    ReleaseLiteralBlock801(payload.Identity);
                    oldBlocks508.Remove(payload.Identity);
                    mapHeaders517.Remove(payload.Identity);
                }
                throw;
            }
        }
    }
}
