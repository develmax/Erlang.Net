namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // Structural headers are genuine stored state, not a calculated footprint.
    // They retire with the corresponding registered payload block. They are
    // deliberately excluded from the old private payload-word snapshot.
    private readonly Dictionary<long, OwnedMapHeader> mapHeaders517 = new();

    internal PreparedOwnedMap PrepareMap517(MapTerm source)
    {
        if (Monitor.IsEntered(Gate))
            throw new InvalidOperationException(OwnedMapPayloadNames.PreparationRequired);

        return PreparedOwnedMap.Capture(runtime, source);
    }

    internal OwnedMapHeader ReadMapHeader517(ProcessTermSequence payload)
    {
        if (LiteralDomain800 is { IsSealed800: true } domain)
        {
            using var reader = domain.EnterRead800(payload);

            return ReadLiteralMapHeaderCore800(payload);
        }
        lock (Gate) return ReadLiteralMapHeaderCore800(payload);
    }

    private OwnedMapHeader ReadLiteralMapHeaderCore800(ProcessTermSequence payload)
    {
        if (!ReferenceEquals(payload.Owner, this)
            || !blocks.TryGetValue(payload.Identity, out var active) || !ReferenceEquals(active, payload)
            || !mapHeaders517.TryGetValue(payload.Identity, out var header))
            throw new ObjectDisposedException(OwnedMapPayloadNames.HeaderMissing);

        int encodedLength = EncodedMapHeader.WordCount(header);
        if (encodedLength != payload.HeaderWords526
            || encodedLength > 0 && payload.Slab.Cells.ReadHeader526(payload.AllocationOffset526) != EncodedMapHeader.First(header)
            || encodedLength == 2 && payload.Slab.Cells.ReadHeader526(payload.AllocationOffset526 + 1) != checked((nuint)header.PairCount))
            throw new InvalidOperationException(CellStorageNames.InvalidHeader);

        return header;
    }

    private ProcessTermSequence AllocateMap517(
        Term[] cells,
        OwnedMapHeader header,
        List<ProcessTermSequence> transaction,
        ProcessTermSlab? fragment = null
    )
    {
        if (cells.Length == 0 || header.PayloadArity != cells.Length)
            throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
        transaction.EnsureCapacity(checked(transaction.Count + 1));
        mapHeaders517.EnsureCapacity(checked(mapHeaders517.Count + 1));
        var payload = AllocateEncoded526(
            cells,
            EncodedMapHeader.Words(header),
            fragment: fragment,
            immutableLiteralOnlyClosure132: cells.All(IsImmutableMapLiteralCell302),
            immutableReadonlyCaptureClosure138: cells.All(IsImmutableMapReadonlyCell302),
            immutableNoBackingClosure192: cells.All(IsImmutableMapNoBackingCell302),
            immutableNoBinaryClosure192: cells.All(IsImmutableMapNoBinaryCell302)
        );
        transaction.Add(payload);
        mapHeaders517.Add(payload.Identity, header);

        return payload;
    }

    internal MapTerm CreateMap517(PreparedOwnedMap prepared, ProcessTermFrame construction, Term[] copiedChildren)
    {
        if (Monitor.IsEntered(Gate))
            throw new InvalidOperationException(OwnedMapPayloadNames.PreparationRequired);
        using var admission = prepared.EnterUse517();
        var inputs = (Term[])copiedChildren.Clone();
        if (inputs.Length != prepared.Children.Count)
            throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
        var input = new TupleTerm(inputs);
        ProcessTermConstruction custody = construction.BeginConstruction514(input);
        using PreparedMapGraph maps = PrepareMapGraph517(input, true);
        maps.AttachNodes526(prepared, true);
        using PreparedMapGraphUse admitted = maps.AdmitBuilds517();
        lock (Gate)
        {
            var copied = (TupleTerm)AdoptGuest507(
                input,
                custody,
                maps,
                admitted
            );

            return CreateMapWithCustody517(
                prepared,
                custody,
                copied.Items.ToArray(),
                admission
            );
        }
    }

    internal MapTerm CreateMapWithCustody517(
        PreparedOwnedMap prepared,
        ProcessTermConstruction construction,
        Term[] copiedChildren,
        PreparedOwnedMapUse admission,
        ProcessTermSlab? fragment = null
    )
    {
        // Caller acquired this before entering every enclosing heap gate.
        // It is released only after the final slot has been published.
        if (!admission.IsFor517(prepared))
            throw new ObjectDisposedException(nameof(PreparedOwnedMapUse));
        if (!ReferenceEquals(prepared.Runtime, runtime))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        var copied = (Term[])copiedChildren.Clone();
        if (copied.Length != prepared.Children.Count
            || copied.Length != (prepared.FlatKeys is null ? prepared.Nodes[0].Children.Length : checked(prepared.Count + 1)))
            throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
        lock (Gate)
        {
            if (closing || !frames.Contains(construction.Frame517) || construction.Frame517.IsDisposed)
                throw new ObjectDisposedException(OwnedMapPayloadNames.ConstructionRequired);
            using var provisional = Enter();
            ProcessTermConstruction fork = provisional.BeginMapFork517(construction, copied);
            var allocated = new List<ProcessTermSequence>();
            try
            {
                var rows = new OwnedMapRow[prepared.Count];
                ProcessTermSequence rootPayload;
                TupleTerm? flatKeys = null;
                HamtViewNode? hamtRoot = null;
                if (prepared.FlatKeys is { } keyOrder)
                {
                    if (!keyOrder.SequenceEqual(prepared.Physical))
                        throw new NotSupportedException(OwnedMapPayloadNames.InvalidShape);
                    flatKeys = copied[0] as TupleTerm
                        ?? throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
                    IReadOnlyList<Term> keysPayload;
                    if (prepared.Count == 0 && IsAuthenticatedEmptyTuple803(flatKeys))
                        keysPayload = flatKeys.Items;
                    else if (IsLoaderMapKeys565(flatKeys))
                        keysPayload = flatKeys.Items;
                    else if ((IsAuthenticatedLiteral801(flatKeys) || IsOwnedLocal(flatKeys)) && flatKeys.OwnedStorage506 is ProcessTermSequence ownedKeys)
                        keysPayload = ownedKeys;
                    else
                        throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
                    if (keysPayload.Count != prepared.Count)
                        throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
                    var body = new Term[checked(prepared.Count + 1)];
                    body[0] = flatKeys;
                    for (int index = 0; index < prepared.Physical.Length; index++)
                        body[index + 1] = copied[index + 1];
                    rootPayload = AllocateMap517(
                        body,
                        new(
                            OwnedMapHeaderKind.FlatMap,
                            body.Length,
                            prepared.Count,
                            0
                        ),
                        allocated,
                        fragment
                    );
                    for (int index = 0; index < prepared.Physical.Length; index++)
                        rows[prepared.Physical[index]] = new(
                            keysPayload,
                            index,
                            rootPayload,
                            index + 1
                        );
                }
                else
                {
                    (rootPayload, hamtRoot) = BuildSharedHamt526(
                        prepared,
                        copied,
                        allocated,
                        rows
                    );
                }
                var payloadView = new OwnedMapPayload(
                    rootPayload,
                    rows,
                    (int[])prepared.Physical.Clone(),
                    (int[])prepared.Canonical.Clone(),
                    (int[])prepared.Arithmetic.Clone()
                );
                MapTerm map = NativeMapMaterialization.PublishOwned517(
                    runtime,
                    prepared.Domain,
                    payloadView,
                    flatKeys,
                    hamtRoot,
                    prepared.HashRetention,
                    prepared.LogicalOrigin517
                );
                construction.Publish(map);
                fork.CommitFork517();

                return map;
            }
            catch
            {
                // No partially constructed map is exposed; retire provisional
                // roots before rolling back their payload/header allocations.
                fork.RollbackFork517();
                provisional.Dispose();
                foreach (var payload in allocated)
                {
                    // Reset every per-length slab hint when rollback opens an
                    // earlier hole, just like collection and base allocation.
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
