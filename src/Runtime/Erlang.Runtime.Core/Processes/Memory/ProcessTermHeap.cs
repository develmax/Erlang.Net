namespace Erlang;

// Pilot payload backend: real managed pointer-word slabs, explicit registered
// root frames. No implicit CLR root scanning and no public resource estimates.
internal sealed partial class ProcessTermHeap(ProcessRuntime runtime)
{
    internal object Gate { get; } = new();
    // Module literals outlive process generations and have a distinct owner.
    private NativeAllocationArena? SlabStorage => LiteralDomain800 is null ? runtime.HeapStorage : null;
    private string YoungType { get; init; } = AllocatorGatherNames.HeapType;

    internal static ProcessTermHeap CreateMessageFragment(ProcessRuntime runtime)
        => new(runtime) { YoungType = AllocatorGatherNames.FragmentType };

    private long managedStackWords;
    internal long ManagedStackWords => Interlocked.Read(ref managedStackWords);
    internal ProcessOwnedWordArena? BeamStack { get; init; }
    private long occupiedWords;
    private long BeamStackWords => BeamStack?.ReservedWords ?? 0;

    internal void AdjustManagedStack(long delta) => Interlocked.Add(ref managedStackWords, delta);

    internal long FreeWords
    {
        get
        {
            lock (Gate)
                return Math.Max(0, capacityWords - occupiedWords - BeamStackWords - fragmentFreeWords);
        }
    }

    private long nurseryWords;
    // Only for private message fragments, which never collect or allocate
    // again after publication. Includes headers but excludes slab slack.
    internal long UncollectedFragmentWords => Volatile.Read(ref nurseryWords);
    private long capacityWords;
    internal long CapacityWords => Volatile.Read(ref capacityWords);

    private long binaryPressureWords;

    internal ulong BinaryPressureWords => (ulong)Volatile.Read(ref binaryPressureWords);

    // Called under Gate after all fallible publication work. Several views
    // in the same graph can promote the very same BinRef.
    internal void PublishOffheapHeader(NativeOffheapHeader header)
    {
        if (header.Published) return;
        header.Published = true;
        binaryPressureWords += header.PressureWords;
    }

    internal bool NurseryFull => (ulong)Volatile.Read(ref nurseryWords) >= Math.Max(MinimumHeapWords, ProcessTermNames.LastFibonacciSlabWords)
        || YoungBinaryHeapFull;

    internal bool YoungBinaryHeapFull => YoungBinaryWords > youngBinaryLimit;

    private readonly List<ProcessTermSlab> slabs = new();
    private readonly Dictionary<long, ProcessTermSequence> blocks = new();
    private readonly HashSet<ProcessTermFrame> frames = new();
    internal long AllocationSlabVisits519 { get; private set; }
    private readonly Dictionary<int, int> allocationCandidates519 = new();
    private long identity;
    private bool closing;
    private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal ProcessTermHeapSnapshot Snapshot
    {
        get
        {
            lock (Gate)
                return new(
                    slabs.Sum(slab => (long)slab.Cells.Length),
                    blocks.Values.Sum(block => (long)block.Count),
                    blocks.Count,
                    frames.Count
                );
        }
    }

    // Each process starts with real young storage, even if the entry arguments
    // are immediate. Detached message heaps still allocate on first use.
    internal void EnsureInitialCapacity()
    {
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            if (capacityWords == 0)
                AddSlab(InitialSlabSize(ProcessTermNames.InitialReferenceSlabWords));
        }
    }

    internal void EnsureManagedStackCapacity()
    {
        if (ManagedStackWords > 0)
            EnsureInitialCapacity();
    }

    // ERTS reserves Y slots inside the heap block. Our native arena owns
    // their handles separately, but guest allocations must leave room for
    // the live words and copying peaks must include both native allocations.
    internal void EnsureBeamStackCapacity()
    {
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            long needed = checked(occupiedWords + BeamStackWords - PromotedWords - FragmentUsedWords);
            long capacity = YoungCapacityWords;
            if (needed <= capacity)
                return;
            long target = (long)ProcessRuntime.HeapClasses.Next((ulong)needed);
            AddSlab(checked((int)(target - capacity)));
        }
    }

    private int InitialSlabSize(int requested)
        => Math.Max(requested, (int)Math.Min(MinimumHeapWords, ProcessTermNames.LastFibonacciSlabWords));

    // Called under Gate.
    private ProcessTermSlab AddSlab(int size, bool promotion = false)
    {
        string type = promotion ? AllocatorGatherNames.OldHeapType : YoungType;
        var slab = new ProcessTermSlab(size, SlabStorage, type) { SourceLocations = allocatingSourceLocation };
        try
        {
            slabs.Add(slab);
            if (slab.SourceLocations)
                sourceLocationCapacity += size;
            else
                Interlocked.Add(ref capacityWords, size);

            return slab;
        }
        catch
        {
            slab.Cells.Dispose();
            throw;
        }
    }

    private ProcessTermSlab? promotionSpace;
    private long PromotedWords => promotionSpace is { } old ? old.Cells.Length - old.FreeWords : 0;

    internal long YoungCapacityWords
    {
        get
        {
            lock (Gate) return CapacityWords - (promotionSpace?.Cells.Length ?? 0) - fragmentCapacity;
        }
    }

    internal long YoungFreeWords
    {
        get
        {
            lock (Gate) return Math.Max(0, FreeWords - (promotionSpace?.FreeWords ?? 0));
        }
    }

    // Extend the arena so promotion does not consume the young allowance.
    internal void SetPromotionSpace(ulong words)
    {
        lock (Gate)
        {
            if (promotionSpace is { } prior)
            {
                if ((ulong)prior.Cells.Length == words) return;
                if (prior.FreeWords == prior.Cells.Length)
                {
                    allocationCandidates519.Clear();
                    slabs.Remove(prior);
                    Interlocked.Add(ref capacityWords, -prior.Cells.Length);
                    prior.Dispose();
                }
                // A mixed slab with live allocations remains a regular slab.
                else prior.Cells.ReturnToHeap();
                promotionSpace = null;
            }
            if (words != 0 && words <= ProcessTermNames.LastFibonacciSlabWords)
                promotionSpace = AddSlab((int)words, promotion: true);
        }
    }

    private const int HibernateReserve = ProcessMemoryLayout.ReservedHeapWords + 1;

    // Called with Gate held after the hibernation sweep. Empty line-table
    // and fragment slabs cannot contain addresses needed by a survivor.
    private void RemoveEmptyHibernateSlabs(bool keepFrames = false)
    {
        allocationCandidates519.Clear();
        slabs.RemoveAll(slab =>
        {
            if (slab.FreeWords != slab.Cells.Length) return false;
            // The separate Y arena and continuation slots can be the
            // entire live state. An empty term graph still needs that space.
            if (keepFrames && !slab.SourceLocations && !slab.BifFragment) return false;
            if (slab.SourceLocations)
                sourceLocationCapacity -= slab.Cells.Length;
            else
                Interlocked.Add(ref capacityWords, -slab.Cells.Length);
            slab.Dispose();

            return true;
        });
        RefreshFragmentStorage();
    }

    // The saved continuation reserves a cell outside the term graph.
    // Keep its slab fixed until the actor resumes.
    internal (ProcessTermSlab Slab, int Offset) BeginHibernate(bool limited)
        => BeginHibernateWithFrames(limited, false);

    internal (ProcessTermSlab Slab, int Offset) BeginHibernateWithFrames(bool limited, bool keepFrames)
    {
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            promotionSpace?.Cells.ReturnToHeap();
            promotionSpace = null;
            RemoveEmptyHibernateSlabs(keepFrames);
            if (limited && !keepFrames)
                ShrinkHibernationInPlace();

            // The major sweep normally left one compact young arena with
            // exactly this reserve. A pinned or segmented arena stays intact.
            var sleep = slabs.FirstOrDefault(slab => !slab.SourceLocations && !slab.BifFragment
                && slab.FreeWords >= HibernateReserve) ?? AddSlab(HibernateReserve);
            int offset = sleep.Reserve(1);
            if (offset < 0) throw new InvalidOperationException(nameof(BeginHibernate));
            occupiedWords++;

            return (sleep, offset);
        }
    }

    // Resume releases the saved continuation. The first instruction that
    // actually needs more words triggers the ordinary generational check.
    // A receive loop with no saved Y registers can stay in the compact slab.
    internal void EndHibernate((ProcessTermSlab Slab, int Offset) sleep)
    {
        lock (Gate)
            ReleaseAllocation519(sleep.Slab, sleep.Offset, 1);
    }

    internal ProcessTermFrame Enter()
    {
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            var frame = new ProcessTermFrame(this);
            try
            {
                frames.Add(frame);

                return frame;
            }
            catch
            {
                frame.Dispose();
                throw;
            }
        }
    }

    internal ProcessTermBorrow Borrow(ProcessTermFrame caller, Term value)
        => BorrowWithLiteral801(caller, value, null);

    internal ProcessTermBorrow BorrowWithLiteral801(ProcessTermFrame caller, Term value, ModuleLiteralRoots? carriedLiteral801)
    {
        lock (Gate)
            if (!frames.Contains(caller) || caller.IsDisposed)
                throw new ObjectDisposedException(nameof(ProcessTermFrame));
        using ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(this, value, carriedLiteral801);
        lock (Gate)
        {
            if (!frames.Contains(caller) || caller.IsDisposed)
                throw new ObjectDisposedException(nameof(ProcessTermFrame));
            using var literalAdmission = EnterLiteralAdmission801(literalRoots);
            ValidateLocalGraph(value);
            var frame = new ProcessTermFrame(this);
            try
            {
                frame.InitializeBorrow506(value);
                var borrow = new ProcessTermBorrow(this, frame, value);
                frames.Add(frame);

                return borrow;
            }
            catch
            {
                frame.Dispose();
                throw;
            }
        }
    }

    internal PreparedTermTransfer Prepare(ProcessTermFrame caller, Term value)
        => PrepareBorrow(Borrow(caller, value));

    internal PreparedTermTransfer PrepareBorrow(ProcessTermBorrow borrow)
        => PrepareBorrowAtomics586(borrow, false);

    internal PreparedTermTransfer PrepareBorrowAtomics586(ProcessTermBorrow borrow, bool? exportHostAtomics586)
    {
        if (!ReferenceEquals(borrow.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        ObjectDisposedException.ThrowIf(borrow.IsDisposed, borrow);
        try
        {
            // No heap or dictionary gate is held by callers here. Typed recipe
            // factories and external-node discovery can acquire runtime locks.
            Term portable = OwnedTermDetachedCopy.CopyAtomics586(runtime, borrow.Value, exportHostAtomics586);

            return new(borrow, portable);
        }
        catch
        {
            borrow.Dispose();
            throw;
        }
    }

    // Internal guest send only. The actual borrow owns the admitted source
    // literals until the synchronous publication capture takes its own holder.
    internal PreparedTermTransfer PrepareGuestSendBorrow824(ProcessTermBorrow borrow)
    {
        if (!ReferenceEquals(borrow.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        ObjectDisposedException.ThrowIf(borrow.IsDisposed, borrow);
        ModuleLiteralRoots? literalRoots = null;
        try
        {
            literalRoots = ModuleLiteralRoots.Capture801(this, borrow.Value);
            Term portable = OwnedTermDetachedCopy.CopyGuestLiteral801(runtime, borrow.Value, literalRoots);
            ModuleLiteralRoots? completedRoots = literalRoots;
            literalRoots = null;
            completedRoots?.Dispose();

            return new(borrow, portable);
        }
        catch (Exception original)
        {
            List<Exception>? failures = null;
            try
            {
                literalRoots?.Dispose();
            }
            catch (Exception cleanup)
            {
                (failures ??= new()).Add(cleanup);
            }
            try
            {
                borrow.Dispose();
            }
            catch (Exception cleanup)
            {
                (failures ??= new()).Add(cleanup);
            }
            if (failures is not null)
            {
                failures.Insert(0, original);
                throw new AggregateException(failures);
            }

            throw;
        }
    }

    internal Term ImportPrepared(
        Term portable,
        PreparedMapGraph maps,
        ProcessTermConstruction construction,
        PreparedMapGraphUse admitted
    )
    {
        // Hash plans already exist; no runtime/index callback under this gate.
        // Legacy unsupported map layouts keep their exact existing path.
        return OwnedTermTransfer.Copy(
            portable,
            this,
            maps,
            construction,
            admitted
        );
    }

    internal bool IsOwnedLocal(Term value)
    {
        if (Storage(value) is not { } block)
            return false;
        if (!ReferenceEquals(block.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        if (!blocks.TryGetValue(block.Identity, out var active) || !ReferenceEquals(active, block))
            throw new ObjectDisposedException(nameof(ProcessTermSequence));

        return true;
    }

    internal Term Export(ProcessTermFrame caller, Term value)
    {
        if (ImmediateTermRoot.IsEmpty(value))
            lock (Gate)
            {
                // Same real caller admission, no ambient actor or mode flag.
                // Closing/disposed/foreign/unregistered callers keep old errors.
                if (caller is not null && IsRegisteredOpenImmediateFrame157(caller))
                    return value is Integer number ? new Integer(number.Value) : Nil.Value;
            }
        using PreparedTermTransfer prepared = PrepareBorrowAtomics586(Borrow(caller!, value), true);

        return prepared.Portable;
    }

    // The existing first-iteration closure admission, with identical literal,
    // ownership, immutable-shape and actual sidecar checks. Caller holds H.
    private bool TryValidateLocalClosure483(Term current)
    {
        if (IsAuthenticatedLiteral801(current)) return true;
        // Check ownership before reading a sequence; never take another
        // process heap gate while holding this process's gate.
        if (Storage(current) is { } storage)
        {
            _ = IsOwnedLocal(current); // Foreign/stale checks ALWAYS precede shortcut.
            if (current is Cons or TupleTerm or FunctionTerm or MapTerm or HamtBitmapTerm && storage is ProcessTermSequence immutableClosure
                && (immutableClosure.HasImmutablePlainClosure550 || immutableClosure.HasImmutableNoBackingClosure192)
                && CanUseImmutableClosure293(current, immutableClosure)) return true;
            if (current is Cons or TupleTerm or FunctionTerm or MapTerm or HamtBitmapTerm
                && storage is ProcessTermSequence { IsMutableSequenceToken814: false } literalBlock
                && CanUseImmutableClosure293(current, literalBlock)
                && (literalBlock.HasImmutableLiteralOnlyClosure132 || literalBlock.HasImmutableReadonlyCaptureClosure138)
                && literalBlockRoots801.TryGetValue(literalBlock.Identity, out ModuleLiteralRoots? literalCustody))
            {
                // H keeps this actual block's constructor-captured custody
                // registered until physical reclamation. Authenticate its
                // live bundle; no arena lease or new authority is acquired.
                using ModuleLiteralRoots held = literalCustody.Retain801();

                return true;
            }
        }

        return false;
    }

    private void ValidateLocalGraph(Term value)
    {
        if (TryValidateLocalClosure483(value) || value is Atom || ImmediateTermRoot.IsEmpty(value)) return;
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Term>();
        pending.Push(value);
        while (pending.TryPop(out Term? current))
        {
            if (!seen.Add(current))
                continue;
            if (TryValidateLocalClosure483(current)) continue;
            if (TryInlineRemainder(current, out var rest))
            {
                pending.Push(rest);
                continue;
            }
            // Apply the same terminal proof as for a standalone root.
            // Every possible owner or stale storage stays in the normal walk.
            foreach (Term child in NativeMapOwnedRoots.SnapshotChildren542(current))
                if (child is not Atom && !ImmediateTermRoot.IsEmpty(child))
                    pending.Push(child);
        }
    }

    internal Term CreateTuple(Term[] children) => CreateTupleOn(children, null);

    internal Term CreateTupleOn(Term[] children, ProcessTermSlab? fragment)
        => children.Length == 0 ? CanonicalEmptyTuple803 : new TupleTerm(AllocateEncoded526(
            children,
            [EncodedMapHeader.Tuple(children.Length)],
            fragment: fragment,
            noIncomingNames: children.All(HasNoIncomingNames),
            immutablePlainClosure550: children.All(IsImmutablePlainClosure550),
            immutableLiteralOnlyClosure132: children.All(IsImmutableLiteralOnlyClosure132),
            immutableReadonlyCaptureClosure138: children.All(IsImmutableReadonlyCaptureClosure138),
            immutableNoBackingClosure192: children.All(IsImmutableNoBackingClosure192),
            immutableNoBinaryClosure192: children.All(IsImmutableNoBinaryClosure192),
            immutableLiteralEdges397: children.All(IsImmutableLiteralEdges397),
            immutableNativePublishedClosure441: children.All(IsImmutableNativePublishedClosure441)
        ));

    // An inline binary has no atoms, node names or nested terms. Accept
    // only a physically validated block from this heap. Keep wrappers,
    // resource binaries and foreign or stale cells on the normal path.
    private bool HasNoIncomingNames(Term value)
        => value is Nil || value is Integer && Storage(value) is null && IsImmediateInteger559(value)
            || value is BitString { OwnedHeapBits: not null } && IsImmutableNoBackingClosure192(value)
            || value is Cons or TupleTerm
            && Storage(value) is ProcessTermSequence { HasNoIncomingNames: true } block
            && ReferenceEquals(block.Owner, this) && IsOwnedLocal(value) && CanUseImmutableClosure293(value, block);

    // For a local, immutable, name-free graph with no external backing,
    // require a direct bitstring or an actual witness from a child block.
    private static bool ContainsInlineBits(Term[] children)
    {
        foreach (var child in children)
        {
            if (child is BitString { OwnedHeapBits: not null } || child is Cons or TupleTerm
                && Storage(child) is ProcessTermSequence { ContainsInlineBits: true })
                return true;
        }

        return false;
    }

    private bool HasInlineHead(Term value)
        => value is TupleTerm or Cons
            && Storage(value) is ProcessTermSequence { ContainsInlineBits: true, HasImmutableNativePublishedClosure441: true } block
            && ReferenceEquals(block.Owner, this) && IsOwnedLocal(value) && CanUseImmutableClosure293(value, block);

    private long InlineEnd(Term tail, long id)
        => tail is Cons && Storage(tail) is ProcessTermSequence { InlinePrefixEnd: > 0 } next
            && ReferenceEquals(next.Owner, this) && IsOwnedLocal(tail) && CanUseImmutableClosure293(tail, next)
            ? next.InlinePrefixEnd : id;

    // Only metadata walks under the heap gate. The collector always reads
    // both cells of every cons. The first uncovered tail can contain any
    // term, including native resources, and goes back to the normal walker.
    internal bool TryInlineRemainder(Term value, out Term rest)
    {
        if (value is Cons && Storage(value) is ProcessTermSequence { InlinePrefixEnd: > 0 } first
            && ReferenceEquals(first.Owner, this) && IsOwnedLocal(value) && CanUseImmutableClosure293(value, first)
            && blocks.TryGetValue(first.InlinePrefixEnd, out var last))
        {
            rest = last[1];

            return true;
        }
        rest = value;

        return false;
    }

    internal bool CanSkipNameDiscovery(Term value, ProcessTermSequence block, RuntimeKnownNodes nodes)
    {
        lock (Gate)
            return ReferenceEquals(runtime.KnownNodes, nodes) && ReferenceEquals(Storage(value), block)
                && block.HasNoIncomingNames && IsOwnedLocal(value) && CanUseImmutableClosure293(value, block);
    }

    private bool IsImmutablePlainClosure550(Term value)
        => value is Nil or Atom || value is Integer && Storage(value) is null && IsImmediateInteger559(value)
            || value is Cons or TupleTerm
            && Storage(value) is ProcessTermSequence { HasImmutablePlainClosure550: true } storage
            && ReferenceEquals(storage.Owner, this) && IsOwnedLocal(value);

    // This proof says only that existing 524/512 literal terminals and
    // immediate values exhaust the graph. It grants NO literal authority.
    // Actual AllocateEncoded526 still captures/retains every literal edge.
    private bool IsImmutableLiteralOnlyClosure132(Term value)
    {
        if (value is Nil or Atom || value is Integer && Storage(value) is null && IsImmediateInteger559(value))
            return true;
        if (Storage(value) is RuntimeEmptyTupleStorage)
            return IsAuthenticatedLiteral801(value);
        if (Storage(value) is not ProcessTermSequence block)
            return false;
        if (block.Owner is ProcessTermHeap owner && owner.LiteralDomain800 is { IsSealed800: true })
            return IsAuthenticatedLiteral801(value);

        // Ownership/activity is checked before consuming the constructor flag.
        return value is Cons or TupleTerm or FunctionTerm or MapTerm or HamtBitmapTerm && ReferenceEquals(block.Owner, this) && IsOwnedLocal(value)
            && block.HasImmutableLiteralOnlyClosure132 && CanUseImmutableClosure293(value, block);
    }

    internal Term CreateCons(Term head, Term tail) => CreateConsOn(head, tail, null);

    internal Term CreateConsOn(Term head, Term tail, ProcessTermSlab? fragment)
    {
        // Only this fresh immutable Cons allocation may certify the closure.
        // No boxed head, portable tail, foreign/stale block or mutable tuple is
        // eligible. All other graphs retain the full validation walk.
        bool immediateHead = head is Nil or Atom
            || head is Integer && Storage(head) is null && IsImmediateInteger559(head);
        bool immediateClosure = immediateHead && (tail is Nil || tail is Cons
            && Storage(tail) is ProcessTermSequence { HasImmediateConsClosure: true } tailStorage
            && ReferenceEquals(tailStorage.Owner, this) && IsOwnedLocal(tail));

        return new Cons(AllocateEncoded526(
            [head, tail],
            [],
            fragment: fragment,
            immediateConsClosure: immediateClosure,
            inlinePrefix: HasInlineHead(head),
            noIncomingNames: HasNoIncomingNames(head) && HasNoIncomingNames(tail),
            immutablePlainClosure550: IsImmutablePlainClosure550(head) && IsImmutablePlainClosure550(tail),
            immutableLiteralOnlyClosure132: IsImmutableLiteralOnlyClosure132(head) && IsImmutableLiteralOnlyClosure132(tail),
            immutableReadonlyCaptureClosure138: IsImmutableReadonlyCaptureClosure138(head) && IsImmutableReadonlyCaptureClosure138(tail),
            immutableNoBackingClosure192: IsImmutableNoBackingClosure192(head) && IsImmutableNoBackingClosure192(tail),
            immutableNoBinaryClosure192: IsImmutableNoBinaryClosure192(head) && IsImmutableNoBinaryClosure192(tail),
            immutableLiteralEdges397: IsImmutableLiteralEdges397(head) && IsImmutableLiteralEdges397(tail),
            immutableNativePublishedClosure441: IsImmutableNativePublishedClosure441(head) && IsImmutableNativePublishedClosure441(tail)
        ));
    }

    private ProcessTermSequence AllocateEncoded526(
        Term[] children,
        nuint[] headers,
        nuint[]? numeric = null,
        bool immediateConsClosure = false,
        bool immutablePlainClosure550 = false,
        bool mutableSequenceToken814 = false,
        bool immutableLiteralOnlyClosure132 = false,
        bool immutableReadonlyCaptureClosure138 = false,
        bool immutableNoBackingClosure192 = false,
        bool immutableNoBinaryClosure192 = false,
        bool immutableLiteralEdges397 = false,
        bool immutableNativePublishedClosure441 = false,
        bool noIncomingNames = false,
        bool inlinePrefix = false,
        bool dictionaryPair = false,
        ProcessTermSlab? fragment = null
    )
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        ObjectDisposedException.ThrowIf(closing && frames.Count == 0, this);
        if (LiteralDomain800 is { IsSealed800: true }) throw new InvalidOperationException(ModuleLiteralNames.Immutable);
        using ModuleLiteralRoots? literalChildren = children.Length == 0 || HasEmptyPairCapture(children) ? null
            : ModuleLiteralRoots.CaptureAllocationChildren(this, children);
        if (literalChildren is not null) literalBlockRoots801.EnsureCapacity(checked(literalBlockRoots801.Count + 1));
        numeric ??= [];
        int physicalWords = checked(children.Length + headers.Length + numeric.Length);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(physicalWords);
        // Caller holds Gate throughout complete graph import + root publication.
        ProcessTermSlab? selected = null;
        int offset = -1;
        int allocationClass = allocatingSourceLocation ? -physicalWords : physicalWords;
        int selectedIndex = allocationCandidates519.TryGetValue(allocationClass, out int candidate)
            ? candidate : 0;
        if (fragment is not null)
        {
            if (!ReferenceEquals(fragment.FragmentOwner, this) || fragment.Cells.Disposed526 || allocatingSourceLocation)
                throw new InvalidOperationException(nameof(fragment));
            offset = fragment.ReservePacked(physicalWords);
            if (offset < 0) throw new InvalidOperationException(nameof(fragment));
            selected = fragment;
            fragmentFreeWords -= physicalWords;
            selectedIndex = slabs.Count;
        }
        else if (!allocatingSourceLocation && occupiedWords + physicalWords + BeamStackWords + fragmentFreeWords + (promotionSpace?.FreeWords ?? 0) > capacityWords)
            selectedIndex = slabs.Count;
        for (; selectedIndex < slabs.Count; selectedIndex++)
        {
            ProcessTermSlab slab = slabs[selectedIndex];
            if (slab.BifFragment || slab.SourceLocations != allocatingSourceLocation || ReferenceEquals(slab, promotionSpace))
                continue;
            unchecked
            {
                AllocationSlabVisits519++;
            }
            offset = slab.Reserve(physicalWords);
            if (offset < 0)
            {
                allocationCandidates519[allocationClass] = selectedIndex + 1;
                continue;
            }
            selected = slab;
            break;
        }
        if (selected is null)
        {
            int size = ProcessTermNames.InitialReferenceSlabWords;
            int previous = ProcessTermNames.PreviousFibonacciSlabWords;
            while (size < physicalWords)
            {
                int next = size < ProcessTermNames.LastFibonacciSlabWords
                    ? checked(size + previous + 1)
                    : checked(size + size / ProcessTermNames.PostFibonacciGrowthDivisor);
                previous = size;
                size = next;
            }
            // Keep individual allocations bounded. Larger process minima defer the
            // pressure collection across slabs instead of forcing a huge CLR array.
            if (!allocatingSourceLocation && capacityWords == 0)
                size = InitialSlabSize(size);
            else if (!allocatingSourceLocation && (ManagedStackWords > 0 || BeamStackWords > 0) && YoungCapacityWords < ProcessTermNames.LastFibonacciSlabWords)
            {
                // Keep old addresses stable. Back just the gap to the next
                // aggregate size class, provided the entire block fits.
                ulong target = ProcessRuntime.HeapClasses.Next((ulong)(YoungCapacityWords + physicalWords));
                if (target <= ProcessTermNames.LastFibonacciSlabWords)
                    size = checked((int)(target - (ulong)YoungCapacityWords));
            }
            selectedIndex = slabs.Count;
            selected = AddSlab(size);
            unchecked
            {
                AllocationSlabVisits519++;
            }
            offset = selected.Reserve(physicalWords);
        }
        if (!selected.SourceLocations)
            occupiedWords += physicalWords;
        try
        {
            // This insertion can allocate. It is inside the reservation rollback.
            if (fragment is null)
                allocationCandidates519[allocationClass] = selectedIndex;
            long id = checked(identity + 1);
            var block = new ProcessTermSequence(
                this,
                id,
                selected,
                checked(offset + headers.Length + numeric.Length),
                children.Length,
                headers.Length,
                numeric.Length,
                immediateConsClosure,
                immutablePlainClosure550,
                mutableSequenceToken814,
                immutableLiteralOnlyClosure132,
                immutableReadonlyCaptureClosure138,
                immutableNoBackingClosure192,
                immutableNoBinaryClosure192,
                literalChildren is null && !mutableSequenceToken814
                    && (immutableReadonlyCaptureClosure138 || immutableNoBackingClosure192 || immutableLiteralEdges397),
                immutableLiteralEdges397,
                immutableNativePublishedClosure441,
                dictionaryPair
            )
            {
                HasNoIncomingNames = noIncomingNames,
                ContainsInlineBits = noIncomingNames && immutableNoBackingClosure192 && !immutableNoBinaryClosure192
                    && !mutableSequenceToken814 && ContainsInlineBits(children),
                InlinePrefixEnd = inlinePrefix && !noIncomingNames ? InlineEnd(children[1], id) : 0
            };
            selected.Cells.WriteHeaders526(headers, offset);
            selected.Cells.WriteNumeric556(numeric, checked(offset + headers.Length));
            selected.Cells.WriteTerms526(children, checked(offset + headers.Length + numeric.Length));
            // Reserve/retain before publishing either dictionary entry.
            ModuleLiteralRoots? retained = literalChildren?.Retain801();
            try
            {
                if (retained is not null) literalBlockRoots801.Add(id, retained);
                blocks.Add(id, block);
            }
            catch
            {
                if (literalBlockRoots801.Remove(id, out var provisional)) provisional.Dispose();
                else retained?.Dispose();
                throw;
            }
            identity = id;
            if (!selected.SourceLocations)
                nurseryWords += physicalWords;

            return block;
        }
        catch
        {
            ReleaseAllocation519(selected, offset, physicalWords);
            throw;
        }
    }

    private void ReleaseAllocation519(ProcessTermSlab slab, int offset, int length)
    {
        slab.Release(offset, length);
        if (slab.BifFragment)
            fragmentFreeWords += length;
        if (!slab.SourceLocations)
            occupiedWords -= length;
        allocationCandidates519.Clear();
    }

    internal Term Read(ProcessTermSequence block, int index)
    {
        if (LiteralDomain800 is { IsSealed800: true } domain)
        {
            using var reader = domain.EnterRead800(block);

            return ReadLiteralCellCore800(block, index);
        }
        // Internal graph walkers already hold this exact heap monitor. Keep
        // all cell admission checks while avoiding a recursive monitor entry.
        if (Monitor.IsEntered(Gate)) return ReadLiteralCellCore800(block, index);
        lock (Gate) return ReadLiteralCellCore800(block, index);
    }

    private Term ReadLiteralCellCore800(ProcessTermSequence block, int index)
    {
        if (!blocks.TryGetValue(block.Identity, out var current) || !ReferenceEquals(current, block))
            throw new ObjectDisposedException(nameof(ProcessTermSequence));
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, block.Count);

        return block.Slab.Cells[block.Offset + index]!;
    }

    internal long Collect()
     => CollectGeneration508(true, ProcessFullSweepNames.DefaultThreshold).ReclaimedPayloadWords;


    internal void Release(ProcessTermFrame frame)
    {
        frames.Remove(frame);
        FinishRetirement();
    }

    internal Task RetireAsync()
    {
        lock (Gate)
        {
            closing = true;
            FinishRetirement();

            return drained.Task;
        }
    }

    private void FinishRetirement()
    {
        if (!closing || frames.Count != 0)
            return;
        RetireFunctionEntries();
        recordDefinitions.Clear();
        RetireMagicReferences576();
        RetireResourceBinaryDescriptors577();
        RetireNativeHeaders524();
        foreach (ProcessTermSlab slab in slabs)
            slab.Cells.Dispose();
        blocks.Clear();
        ReleaseAllLiteralBlocks801();
        mapHeaders517.Clear();
        oldBlocks508.Clear();
        slabs.Clear();
        Volatile.Write(ref capacityWords, 0);
        occupiedWords = 0;
        fragmentCapacity = fragmentFreeWords = 0;
        sourceLocationCapacity = 0;
        allocationCandidates519.Clear();
        drained.TrySetResult();
    }

    internal static IOwnedTermSequence? Storage(Term term) => term switch
    {
        FunctionTerm function => function.OwnedFunctionStorage,
        NativeRecordTerm record => record.OwnedRecordStorage,
        TupleTerm tuple => tuple.OwnedStorage506,
        MapTerm map => map.OwnedMapPayload?.RootPayload,
        HamtBitmapTerm bitmap => bitmap.OwnedStorage517,
        Cons cons => cons.OwnedStorage506,
        FloatTerm number => number.OwnedStorage556,
        Integer number => number.OwnedStorage559,
        Pid pid => pid.OwnedExternalStorage,
        PortTerm port => port.OwnedExternalStorage,
        ReferenceTerm reference => reference.OwnedExternalStorage ?? (IOwnedTermSequence?)reference.OwnedStorage562,
        BitString binary => binary.OwnedHeapBits ?? (IOwnedTermSequence?)binary.OwnedStorage577,
        _ => null
    };
}
