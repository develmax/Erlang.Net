namespace Erlang;

public sealed partial class ProcessContext
{
    internal ProcessHeapLimit MaximumHeap { get; set; } = ProcessHeapLimit.Default;
    internal bool ExplicitHeapWarning { get; set; }
    internal bool HasSpecificData { get; set; }

    // A managed wrapper can identify module literals shared with a local receiver.
    internal Func<Term, ulong>? ManagedSendObserver { get; set; }

    // Actor-local hint for the next transient argument graph. It does not
    // reserve capacity or count toward reported process memory.
    internal long LastReportArgumentWords { get; set; }

    private int catchLevel;
    internal int CatchLevel => Volatile.Read(ref catchLevel);

    internal void AdjustCatchLevel(int delta) => Interlocked.Add(ref catchLevel, delta);

    // Managed OTP continuations occupy logical stack slots in the process
    // heap. They have no separate native arena to add to the GC budget.
    // BEAM stores the return address separately from the Y-register arena.
    private int beamContinuations;

    internal void PushBeamContinuation() => Interlocked.Increment(ref beamContinuations);

    internal void PopBeamContinuation() => Interlocked.Decrement(ref beamContinuations);

    internal long StackWords(long reserved) =>
        reserved + Volatile.Read(ref beamContinuations) + ManagedStackWords;

    internal long ManagedStackWords => termHeap506?.ManagedStackWords ?? 0;

    internal IDisposable EnterManagedFrame(int locals)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(locals);
        long words = (long)locals + 1; // Saved continuation plus Y registers.
        var heap = TermHeap506;
        var frame = new ManagedFrame(heap, words);
        heap.AdjustManagedStack(words);

        return frame;
    }

    private sealed class ManagedFrame(ProcessTermHeap heap, long words) : IDisposable
    {
        private ProcessTermHeap? owner = heap;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref owner, null) is { } process)
                process.AdjustManagedStack(-words);
        }
    }

    // BeamLocalFrame reserves its Y words against the heap capacity.
    // Pending on-heap fragments still occupy their own space.
    internal (long Heap, long Stack, long Total) PhysicalMemory()
    {
        long stack = OwnedWords504.Snapshot.ReservedWords;
        long heap = termHeap506?.CapacityWords ?? 0;

        return (heap - (termHeap506?.BifFragmentCapacity ?? 0), stack, heap + Mailbox.FragmentCapacityWords());
    }

    // Temporary copying space is released before the process resumes.
    // The promotion reserve extends the shared arena for supported slab sizes.
    private ulong oldHeapBudget;
    internal bool HasOldGeneration => Volatile.Read(ref oldHeapBudget) != 0;

    // Admission reserve until actual guest argument-list publication.
    // Opaque host calls retain only the first-copy budget.
    internal ulong SpawnArgumentWords { get; set; }

    internal bool NeedsBeamCollection(ulong requested)
    {
        var heap = termHeap506;
        ulong capacity = SourceCapacity(heap);
        ulong used = (ulong)OwnedWords504.Snapshot.ReservedWords + SpawnArgumentWords;
        if (requested + used > capacity) return true;
        if (heap is not null)
        {
            // Most instructions fit even including metadata. Avoid a block
            // walk unless the request would cross the physical free space.
            if (requested + SpawnArgumentWords + oldHeapBudget + (ulong)heap.CapacityWords <= capacity + (ulong)heap.FreeWords)
                return false;
            var occupied = heap.AllocationSnapshot(excludeLocations: true);
            used += (ulong)(occupied.NurseryAllocationWords + occupied.SurvivorAllocationWords)
                + Math.Max(oldHeapBudget, (ulong)occupied.OldAllocationWords);
        }

        return requested + used > capacity;
    }

    internal (bool Major, ulong Peak, ulong NextOld, ulong MinorAttempt, ulong HeapBlocks, ulong OldBlocks, ulong AttemptBlocks) PlanCollection(bool requestedMajor, ulong requestedWords)
    {
        var policy = GarbageCollectionPolicy.Snapshot;
        bool major = requestedMajor || policy.MinorCollections >= policy.Threshold
            || termHeap506?.OldBinaryHeapFull == true;
        bool limited = MaximumHeap.Size != 0;
        if (major && !limited) return (true, 0, 0, 0, 0, 0, 0);

        var occupied = termHeap506?.AllocationSnapshot(excludeLocations: true) ?? default;
        ulong mature = (ulong)occupied.SurvivorAllocationWords;
        ulong old = (ulong)occupied.OldAllocationWords;
        ulong young = (ulong)occupied.NurseryAllocationWords + mature;
        ulong fragments = limited || (!major && oldHeapBudget == 0 && mature != 0)
            ? (ulong)Mailbox.FragmentCapacityWords() : 0;
        young += fragments + SpawnArgumentWords;

        // A minor pass needs a destination for objects below high water.
        // The first such allocation uses the next larger class. Later passes
        // reuse that space until promotion cannot fit or a full sweep runs.
        bool attemptMinor = !major;
        ulong nextOld = oldHeapBudget;
        if (!major)
        {
            if (nextOld == 0 && mature != 0)
                nextOld = ProcessRuntime.HeapClasses.Next(young, oneClassLarger: true);
            major = nextOld == 0 || old + mature > nextOld;
        }
        if (!limited) return (major, 0, major ? 0 : nextOld, 0, 0, 0, 0);

        ulong capacity = SourceCapacity(termHeap506);
        ulong minimum = HeapPolicy.MinimumHeapWords;
        ulong source = capacity - Math.Min(Math.Max(oldHeapBudget, old), capacity);
        // A failed minor attempt is checked before the full sweep. Preserve
        // both peaks for the logger even when kill is disabled.
        // erl_gc.c counts the gap from HTOP to HEAP_END, including the
        // stack. Reserve max(size_before, need + S_RESERVED) after it.
        // A small test_heap request must not bump an entire size class.
        ulong before = source + fragments;
        ulong gap = before - Math.Min(before, young);
        ulong required = Math.Max(young, requestedWords + ProcessMemoryLayout.ReservedHeapWords);
        ulong minorDestination = attemptMinor
            ? Math.Max(minimum, ProcessRuntime.HeapClasses.Next(gap + required)) : 0;
        ulong attempt = attemptMinor ? young + nextOld + minorDestination : 0;
        if (major)
        {
            ulong destination = VmStorageBackingEnabled && termHeap506 is { } heap
                ? heap.FullSweepDestination(young + old, Volatile.Read(ref beamContinuations))
                : Math.Max(minimum, ProcessRuntime.HeapClasses.Next(young + old + (ulong)OwnedWords504.Snapshot.ReservedWords));

            return (true, source + fragments + oldHeapBudget + destination, 0, attempt, source + destination, oldHeapBudget, source + minorDestination);
        }

        return (false, attempt, nextOld, 0, source + minorDestination, nextOld, 0);
    }

    internal void CommitCollectionBudget(ulong words)
    {
        termHeap506?.SetPromotionSpace(words);
        oldHeapBudget = words;
        SpawnArgumentWords = 0;
    }

    internal ulong UnoccupiedSlabWords => (ulong)(termHeap506?.FreeWords ?? 0);

    internal bool BinaryCollectionPending => termHeap506?.YoungBinaryHeapFull == true;

    internal bool HeapWarningSent { get; set; }
    internal ulong SharedBinaryWords => termHeap506?.SharedBinaryWords() ?? 0;

    internal Term ChangeMaximumHeap(Term value)
    {
        var next = ProcessHeapLimit.Parse(value);
        if (next.Size != 0 && next.Size < HeapPolicy.MinimumHeapWords)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var previous = MaximumHeap;
        MaximumHeap = next.Resolve(Runtime.MaximumHeapDefault);
        ExplicitHeapWarning = next.Kill is false;
        HeapWarningSent = false;

        return previous.ToTerm();
    }

    internal Term CollectionInfo(ProcessResourcePolicy minima)
    {
        var policy = GarbageCollectionPolicy.Snapshot;

        return Term.List(
            Term.Tuple(Term.A(ProcessSpawnResourceNames.MaximumHeap), MaximumHeap.ToTerm()),
            Term.Tuple(Term.A(ResourcePolicyNames.MinimumBinaryHeap), new Integer(minima.MinimumBinaryHeapWords)),
            Term.Tuple(Term.A(ResourcePolicyNames.MinimumHeap), new Integer(minima.MinimumHeapWords)),
            Term.Tuple(Term.A(ProcessFullSweepNames.Flag), Term.I(policy.Threshold)),
            Term.Tuple(Term.A(ResourcePolicyNames.MinorCollections), Term.I(policy.MinorCollections))
        );
    }
}
