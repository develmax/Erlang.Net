namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly Dictionary<Term, ProcessNativeHeader> nativeHeaders524 = new(ReferenceEqualityComparer.Instance);
    private long nativeIdentity524, nativeHighWater524;
    internal ProcessRuntime Runtime524 => runtime;

    // Caller owns Gate and keeps the complete input graph rooted during admission.
    internal ProcessNativePublication? PrepareNativeHeaders524(Term graph, bool legacyHeaders576 = true)
    {
        if (ImmediateTermRoot.IsEmpty(graph)) return null;
        if (CanSkipNativePublication441(graph)) return null;
        if (!NativeResourceAddresses.AnyLive524 && magicReferences576.Count == 0 && functionEntries.Count == 0)
            return null;
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Term>();
        var targets = new List<(Term Term, NativeResourcePayload Payload)>();
        var promotions = new List<NativeOffheapHeader>();
        var binaryPromotions = new List<ResourceBinaryDescriptor>();
        var functionPromotions = new List<ManagedFunctionDispatchEntry>();
        pending.Push(graph);
        while (pending.TryPop(out Term? value))
        {
            if (IsAuthenticatedLiteral801(value)) continue;
            if (CanSkipNativePublication441(value)) continue;
            if (!seen.Add(value)) continue;
            if (TryInlineRemainder(value, out var rest))
            {
                pending.Push(rest);
                continue;
            }
            // An ENV certificate never hides this function's own dispatch
            // promotion. Unpublished entries are staged before any self skip.
            if (value is FunctionTerm { OwnedFunctionStorage: ProcessTermSequence functionBlock })
            {
                var entry = RequireFunctionEntry(functionBlock, out _);
                if (!entry.Published) functionPromotions.Add(entry);
            }
            // Certified immutable Cons/Tuple graphs contain no native backing/header
            // descendants. The actual live same-heap check precedes the shortcut.
            if (value is Cons or TupleTerm or FunctionTerm or MapTerm or HamtBitmapTerm && Monitor.IsEntered(Gate)
                && Storage(value) is ProcessTermSequence immutableClosure
                && (immutableClosure.HasImmutablePlainClosure550 || immutableClosure.HasImmutableNoBackingClosure192)
                && IsOwnedLocal(value) && CanUseImmutableClosure293(value, immutableClosure)) continue;
            if (value is Cons or TupleTerm or FunctionTerm or MapTerm or HamtBitmapTerm && Monitor.IsEntered(Gate)
                && Storage(value) is ProcessTermSequence literalOnly
                && IsOwnedLocal(value) && literalOnly.HasImmutableLiteralOnlyClosure132
                && CanUseImmutableClosure293(value, literalOnly)) continue;
            if (value is ResourceReferenceTerm { OwnedStorage562: { } storage } && !ReferenceEquals(storage.Owner, this))
                throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
            if (Storage(value) is ProcessTermSequence externalBlock
                && magicReferences576.TryGetValue(externalBlock.Identity, out var externalEntry)
                && ExternalIdentifierLayout.IsKind(externalEntry.Kind))
            {
                _ = RequireNativeOffheapHeader576(externalBlock, externalEntry.Kind);
                if (!externalEntry.Published) promotions.Add(externalEntry);
            }
            bool actualMagic = HasOwnedMagicReference576(value);
            if (actualMagic && value is ResourceReferenceTerm { OwnedStorage562: ProcessTermSequence block })
            {
                NativeOffheapHeader descriptor = RequireMagicReference576(block);
                if (!descriptor.Published)
                    promotions.Add(descriptor);
            }
            bool actualBinary = TryGetResourceBitsDescriptor577(value, out var resourceBits);
            if (actualBinary)
            {
                if (!resourceBits!.Published) binaryPromotions.Add(resourceBits);
                if (!resourceBits.BinRef.Published) promotions.Add(resourceBits.BinRef);
            }
            if (NativeResourceRoots.Direct524(value, runtime) is { } payload
                && legacyHeaders576 && !actualMagic && !actualBinary && !nativeHeaders524.ContainsKey(value))
            {
                if (!ReferenceEquals(runtime, payload.Runtime))
                    throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
                targets.Add((value, payload));
            }
            // An atom, nil or unbacked small integer has no header to
            // publish. Preserve storage and promotion checks for all others.
            foreach (Term child in NativeMapOwnedRoots.SnapshotChildren542(value))
                if (child is not Atom && !ImmediateTermRoot.IsEmpty(child))
                    pending.Push(child);
        }
        if (targets.Count == 0 && promotions.Count == 0 && binaryPromotions.Count == 0 && functionPromotions.Count == 0) return null;
        nativeHeaders524.EnsureCapacity(checked(nativeHeaders524.Count + targets.Count));
        var inserted = new ProcessNativeHeader[targets.Count];
        var publication = new ProcessNativePublication(
            this,
            inserted,
            promotions.ToArray(),
            binaryPromotions.ToArray(),
            functionPromotions.ToArray()
        );
        int admitted = 0;
        try
        {
            foreach (var target in targets)
            {
                long next = checked(nativeIdentity524 + 1);
                IDisposable lease = target.Payload.RetainRoot524();
                ProcessNativeHeader header;
                try
                {
                    header = new(next, target.Term, lease);
                }
                catch
                {
                    lease.Dispose();
                    throw;
                }
                try
                {
                    nativeHeaders524.Add(target.Term, header);
                }
                catch
                {
                    header.Dispose();
                    throw;
                }
                inserted[admitted++] = header;
                nativeIdentity524 = next;
            }

            return publication;
        }
        catch
        {
            publication.Dispose();
            throw;
        }
    }

    internal void RollbackNativeHeaders524(ProcessNativeHeader[] inserted)
    {
        foreach (ProcessNativeHeader? header in inserted)
        {
            if (header is null) continue;
            nativeHeaders524.Remove(header.Term524);
            header.Dispose();
        }
    }

    // Preparation may allocate; no lease or generation state changes yet. The
    // marked set is supplied before common dead-block enumeration for 526.
    private ProcessNativeCollection? PrepareNativeCollection524(HashSet<Term> seen, bool major, HashSet<long> marked)
    {
        if (nativeHeaders524.Count == 0) return null;
        ProcessNativeHeader[] dead = nativeHeaders524.Values
            .Where(header => !seen.Contains(header.Term524) && (major || !header.Old524)).ToArray();
        ProcessNativeHeader[] survivors = nativeHeaders524.Values
            .Where(header => seen.Contains(header.Term524) || (!major && header.Old524)).ToArray();

        // 526 must mark each survivor's actual raw-header block here, including
        // unseen old headers. 524 has no such numeric allocation and invents none.

        return new(
            this,
            dead,
            survivors,
            major,
            nativeIdentity524,
            nativeHighWater524
        );
    }

    internal void CommitNativeCollection524(
        ProcessNativeHeader[] dead,
        ProcessNativeHeader[] survivors,
        bool major,
        long nextHighWater,
        long previousHighWater
    )
    {
        foreach (ProcessNativeHeader header in dead)
        {
            nativeHeaders524.Remove(header.Term524);
            header.DisposeGuestGc536();
        }
        foreach (ProcessNativeHeader header in survivors)
            header.Old524 = !major && (header.Old524 || header.Identity524 <= previousHighWater);
        nativeHighWater524 = nextHighWater;
    }

    private void RetireNativeHeaders524()
    {
        foreach (ProcessNativeHeader header in nativeHeaders524.Values) header.DisposeGuestGc536();
        nativeHeaders524.Clear();
        nativeHighWater524 = nativeIdentity524;
    }
}
