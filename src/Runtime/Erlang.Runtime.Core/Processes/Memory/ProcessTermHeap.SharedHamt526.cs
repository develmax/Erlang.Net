namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal Term CreateSharedMapNode526(
        PreparedOwnedMapNode prepared,
        ProcessTermConstruction construction,
        Term[] copiedChildren,
        PreparedOwnedMapUse admission
    )
    {
        if (!admission.IsFor517(prepared.Owner) || !ReferenceEquals(prepared.Owner.Runtime, runtime))
            throw new InvalidOperationException(OwnedMapPayloadNames.PreparationRequired);
        Term[] cells = (Term[])copiedChildren.Clone();
        int expected = prepared.Shape.Row >= 0 ? 2 : prepared.Shape.Children.Length;
        if (cells.Length != expected)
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
                        prepared.Kind,
                        cells.Length,
                        prepared.PairCount,
                        prepared.Shape.Bitmap
                    ), allocated);
                Term value = prepared.Kind switch
                {
                    OwnedMapHeaderKind.HamtLeafCons => new Cons(payload),
                    OwnedMapHeaderKind.HamtCollision => new TupleTerm(payload),
                    OwnedMapHeaderKind.HamtBitmap when prepared.Source is HamtBitmapTerm source =>
                        new HamtBitmapTerm(
                            source.Domain,
                            source.Ownership,
                            source.Bitmap,
                            payload
                        ),
                    _ => throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape)
                };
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

    private (ProcessTermSequence Payload, HamtViewNode Root) BuildSharedHamt526(
        PreparedOwnedMap prepared,
        Term[] headChildren,
        List<ProcessTermSequence> allocated,
        OwnedMapRow[] rows
    )
    {
        var stored = new Term?[prepared.Nodes.Length];
        var payloads = new ProcessTermSequence[prepared.Nodes.Length];
        var views = new HamtViewNode[prepared.Nodes.Length];
        OwnedMapNodePlan head = prepared.Nodes[0];
        if (!head.Head || headChildren.Length != head.Children.Length)
            throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
        for (int index = 0; index < head.Children.Length; index++)
            stored[head.Children[index]] = headChildren[index];
        for (int index = 1; index < prepared.Nodes.Length; index++)
        {
            Term term = stored[index] ?? throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
            if (!IsAuthenticatedLiteral801(term) && !IsOwnedLocal(term) || Storage(term) is not ProcessTermSequence payload)
                throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
            OwnedMapNodePlan shape = prepared.Nodes[index];
            OwnedMapHeaderKind kind = shape.Row >= 0 ? OwnedMapHeaderKind.HamtLeafCons
                : shape.Collision ? OwnedMapHeaderKind.HamtCollision : OwnedMapHeaderKind.HamtBitmap;
            OwnedMapHeader header = ((ProcessTermHeap)payload.Owner).ReadMapHeader517(payload);
            if (header.Kind != kind || header.PairCount != prepared.NodePairCounts526[index]
                || header.Bitmap != shape.Bitmap || payload.Count != (shape.Row >= 0 ? 2 : shape.Children.Length)
                || kind == OwnedMapHeaderKind.HamtLeafCons && term is not Cons
                || kind == OwnedMapHeaderKind.HamtCollision && term is not TupleTerm
                || kind == OwnedMapHeaderKind.HamtBitmap && term is not HamtBitmapTerm)
                throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
            payloads[index] = payload;
            if (shape.Row >= 0)
                rows[shape.Row] = new(
                    payload,
                    0,
                    payload,
                    1
                );
            else
                for (int child = 0; child < shape.Children.Length; child++)
                    stored[shape.Children[child]] = payload[child];
        }
        payloads[0] = AllocateMap517(headChildren,
            new(
                OwnedMapHeaderKind.HamtHead,
                headChildren.Length,
                prepared.Count,
                head.Bitmap
            ), allocated);
        for (int index = prepared.Nodes.Length - 1; index >= 0; index--)
        {
            var children = Array.AsReadOnly(prepared.Nodes[index].Children.Select(child => views[child]).ToArray());
            views[index] = new HamtViewNode(new OwnedMapHamtView(
                (ProcessTermHeap)payloads[index].Owner,
                payloads[index],
                children,
                stored[index]
            ));
        }

        return (payloads[0], views[0]);
    }
}
