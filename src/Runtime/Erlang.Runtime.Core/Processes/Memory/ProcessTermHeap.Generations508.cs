namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly HashSet<long> oldBlocks508 = new();
    private long highWaterIdentity508;
    private ushort minorCollections508;
    private long completedCollections508;

    // A BIF may allocate its result across new slabs while register and
    // argument roots are live. Check the previous young arena limit only
    // after publication and only if the BIF did not itself collect.
    internal (long Limit, long Epoch, long LastBlock) BeginBifAllocation()
    {
        lock (Gate)
            return (Math.Max((long)MinimumHeapWords, capacityWords - fragmentCapacity - (promotionSpace?.Cells.Length ?? 0)),
                completedCollections508, identity);
    }

    internal bool OverflowedBifAllocation((long Limit, long Epoch, long LastBlock) before, long continuations)
    {
        lock (Gate)
        {
            if (before.Epoch != completedCollections508 || before.Limit == 0) return false;
            long remaining = before.Limit - (occupiedWords - FragmentUsedWords - PromotedWords + BeamStackWords + continuations);
            if (remaining < 0) return true;
            if (FragmentUsedWords == 0) return false;

            // Windows x64 OTP 29.2.1 instr_bif.cpp uses the JIT byte address
            // HTOP + mbuf_sz + 3 (AsmJit scale shift zero). This is a trigger
            // only. Capacity, limit and relocation charges always use words.
            return FragmentUsedWords + ProcessMemoryLayout.JitFragmentDisplacementBytes > remaining * IntPtr.Size;
        }
    }

    private long reclaimedPayloadWords508;
    private long reclaimedAllocationWords567;

    internal ProcessTermGenerationSnapshot GenerationSnapshot508
    {
        get
        {
            lock (Gate)
            {
                long nursery = 0, survivor = 0, old = 0;
                foreach (var entry in blocks)
                {
                    if (oldBlocks508.Contains(entry.Key))
                        old += entry.Value.Count;
                    else if (entry.Key <= highWaterIdentity508)
                        survivor += entry.Value.Count;
                    else
                        nursery += entry.Value.Count;
                }

                return new(
                    nursery,
                    survivor,
                    old,
                    completedCollections508,
                    reclaimedPayloadWords508
                );
            }
        }
    }

    // Generational copying collector with pinned-slab fallback. It scans every registered root and old
    // block child, so no write barrier or unregistered CLR-stack root is assumed.
    // Only explicit safe points may call it; Allocate cannot collect while a
    // partially imported graph has unpublished intermediate payload blocks.
    internal ProcessTermCollection CollectGeneration508(bool requestedMajor, ushort fullSweepAfter)
        => CollectWithPromotion(requestedMajor, fullSweepAfter, 0);

    internal ProcessTermCollection CollectWithPromotion(bool requestedMajor, ushort fullSweepAfter, ulong nextOld)
        => CollectBudgeted(
            requestedMajor,
            fullSweepAfter,
            nextOld,
            ulong.MaxValue
        );

    internal ProcessTermCollection CollectBudgeted(
        bool requestedMajor,
        ushort fullSweepAfter,
        ulong nextOld,
        ulong arenaLimit
    )
        => CollectArena(
            requestedMajor,
            fullSweepAfter,
            nextOld,
            arenaLimit,
            null
        );

    internal ProcessTermCollection CollectArena(
        bool requestedMajor,
        ushort fullSweepAfter,
        ulong nextOld,
        ulong arenaLimit,
        (ulong Words, int Continuations, bool Hibernate)? request
    )
        => CollectArenaWithFrames(
            requestedMajor,
            fullSweepAfter,
            nextOld,
            arenaLimit,
            request,
            false
        );

    internal ProcessTermCollection CollectArenaWithFrames(
        bool requestedMajor,
        ushort fullSweepAfter,
        ulong nextOld,
        ulong arenaLimit,
        (ulong Words, int Continuations, bool Hibernate)? request,
        bool keepFrames,
        long liveFragmentsAfter = long.MaxValue,
        ulong warningCommitLimit = 0
    )
    {
        if (LiteralDomain800 is not null) throw new InvalidOperationException(ModuleLiteralNames.Immutable);
        int participant = runtime.CurrentGcParticipant();
        using var microstate = RuntimeMicrostateExecution.EnterState(runtime.Statistics.Microstates, RuntimeMicrostate.Gc);
        lock (Gate)
        {
            bool major = requestedMajor || minorCollections508 >= fullSweepAfter;
            long retainedOld = major ? 0 : PromotedWords;
            using var scratch = CollectionScratch.Rent(blocks.Count);
            var seen = scratch.Seen;
            var marked = scratch.Marked;
            TraceRoots(
                major,
                seen,
                marked,
                liveFragmentsAfter
            );
            MarkResourceBinaryNodes577(seen, major, marked);
            ProcessNativeCollection? nativeCollection = PrepareNativeCollection524(seen, major, marked);
            // erl_gc.c only resizes virtual heaps when there is an off-heap
            // list or writable chain to sweep. Include the last dying header.
            bool sweepOffHeap = HasOffHeapHeaders();
            MagicReferenceSweep? magicCollection = PrepareMagicCollection576(marked, major);
            using WritableBinaryCollection writableCollection = PrepareWritableCollection(marked, major);
            long[] dead = blocks.Keys.Where(id => !marked.Contains(id)
                && (major || !oldBlocks508.Contains(id))).ToArray();
            long reclaimed = dead.Sum(id => (long)blocks[id].Count);
            long reclaimedAllocation = dead.Sum(id => (long)blocks[id].AllocationWords526);
            long completed = checked(completedCollections508 + 1);
            long totalReclaimed = checked(reclaimedPayloadWords508 + reclaimed);
            long totalReclaimedAllocation = checked(reclaimedAllocationWords567 + reclaimedAllocation);
            ushort nextMinor = request is { Hibernate: true } ? minorCollections508
                : major ? (ushort)0 : checked((ushort)(minorCollections508 + 1));
            // The guest budget still decides warnings and kills. If the native
            // copy would exceed the available words, sweep in place instead.
            // A full sweep of a process heap must consolidate BIF fragments
            // and consume or set F_HEAP_GROW, even with no dead cells and no
            // requested words. Borrowed cells and the peak budget still apply.
            bool planProcessHeap = request.HasValue && BeamStack is not null;
            using var evacuation = planProcessHeap || CanCopy(major, dead.Length)
                || request is { Words: > 0 } or { Hibernate: true }
                ? PrepareBudgetedEvacuation(
                    major,
                    marked,
                    nextOld,
                    arenaLimit,
                    scratch.Moves,
                    request,
                    magicCollection,
                    keepFrames,
                    warningCommitLimit
                ) : null;
            // All traversal/validation and checked scalar calculations complete
            // before cells are released or collection state advances.
            nativeCollection?.Commit524();
            writableCollection.Commit();
            magicCollection?.Commit576();
            ForgetFunctionEntries(dead);
            ForgetRecordDefinitions(dead);
            foreach (long id in dead)
            {
                ProcessTermSequence block = blocks[id];
                ReleaseAllocation519(block.Slab, block.AllocationOffset526, block.AllocationWords526);
                blocks.Remove(id);
                ReleaseLiteralBlock801(id);
                mapHeaders517.Remove(id);
                oldBlocks508.Remove(id);
            }
            ForgetResourceBinaryBlocks577(dead);
            evacuation?.Commit();
            RefreshFragmentStorage();
            if (major)
                oldBlocks508.Clear();
            else
                foreach (long id in marked)
                    if (id <= highWaterIdentity508 && !blocks[id].SourceLocationMetadata)
                        oldBlocks508.Add(id);
            highWaterIdentity508 = identity;
            minorCollections508 = nextMinor;
            completedCollections508 = completed;
            nurseryWords = 0;
            if (sweepOffHeap) UpdateBinaryGenerations(major);
            reclaimedPayloadWords508 = totalReclaimed;
            reclaimedAllocationWords567 = totalReclaimedAllocation;
            Hibernated = request is { Hibernate: true };
            runtime.Statistics.RecordVmCollection(reclaimedAllocation);
            // erl_gc.c garbage_collect_hibernate bypasses the scheduler's
            // ordinary GC totals. The physical VM sweep remains observable.
            if (!Hibernated)
                runtime.RecordGcParticipant(participant, reclaimedAllocation);

            // erl_gc.c gc_cost. A minor copies new survivors and promotions
            // once. An additional resize moves only the new young heap.
            // Count cells regardless of sharing, excluding stacks and code.
            long moved = occupiedWords - retainedOld;
            long adjusted = evacuation?.Resized == true ? occupiedWords - PromotedWords : 0;

            return new(
                major,
                reclaimed,
                completed,
                nextMinor
            )
            {
                ReclaimedAllocationWords567 = reclaimedAllocation,
                CollectionReductions = (int)Math.Clamp(moved / 10 + adjusted / 100, 1, int.MaxValue)
            };
        }
    }
}
