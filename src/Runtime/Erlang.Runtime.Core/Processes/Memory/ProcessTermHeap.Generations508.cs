namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly HashSet<long> oldBlocks508 = new();
    private long highWaterIdentity508;
    private ushort minorCollections508;
    private long completedCollections508;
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
        => CollectBudgeted(requestedMajor, fullSweepAfter, nextOld, ulong.MaxValue);

    internal ProcessTermCollection CollectBudgeted(bool requestedMajor, ushort fullSweepAfter,
        ulong nextOld, ulong arenaLimit)
    {
        if (LiteralDomain800 is not null) throw new InvalidOperationException(ModuleLiteralNames.Immutable);
        int participant = runtime.CurrentGcParticipant();
        using var microstate = RuntimeMicrostateExecution.EnterState(runtime.Statistics.Microstates, RuntimeMicrostate.Gc);
        lock (Gate)
        {
            bool major = requestedMajor || minorCollections508 >= fullSweepAfter;
            int estimate = Math.Min(blocks.Count, 16384);
            var seen = new HashSet<Term>(estimate, ReferenceEqualityComparer.Instance);
            var marked = new HashSet<long>(estimate);
            TraceRoots(major, seen, marked);
            MarkResourceBinaryNodes577(seen, major, marked);
            ProcessNativeCollection? nativeCollection = PrepareNativeCollection524(seen, major, marked);
            MagicReferenceSweep? magicCollection = PrepareMagicCollection576(marked, major);
            using WritableBinaryCollection writableCollection = PrepareWritableCollection(marked, major);
            long[] dead = blocks.Keys.Where(id => !marked.Contains(id)
                && (major || !oldBlocks508.Contains(id))).ToArray();
            long reclaimed = dead.Sum(id => (long)blocks[id].Count);
            long reclaimedAllocation = dead.Sum(id => (long)blocks[id].AllocationWords526);
            long completed = checked(completedCollections508 + 1);
            long totalReclaimed = checked(reclaimedPayloadWords508 + reclaimed);
            long totalReclaimedAllocation = checked(reclaimedAllocationWords567 + reclaimedAllocation);
            ushort nextMinor = major ? (ushort)0 : checked((ushort)(minorCollections508 + 1));
            // The guest budget still decides warnings and kills. If the native
            // copy would exceed the available words, sweep in place instead.
            using var evacuation = CanCopy(major, dead.Length, nextOld, arenaLimit)
                ? PrepareEvacuation(major, marked, nextOld) : null;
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
            if (major)
                oldBlocks508.Clear();
            else
                foreach (long id in marked)
                    if (id <= highWaterIdentity508)
                        oldBlocks508.Add(id);
            highWaterIdentity508 = identity;
            minorCollections508 = nextMinor;
            completedCollections508 = completed;
            nurseryWords = 0;
            UpdateBinaryGenerations(major);
            reclaimedPayloadWords508 = totalReclaimed;
            reclaimedAllocationWords567 = totalReclaimedAllocation;
            runtime.Statistics.RecordVmCollection(reclaimedAllocation);
            runtime.RecordGcParticipant(participant, reclaimedAllocation);

            return new(
                major,
                reclaimed,
                completed,
                nextMinor
            )
            {
                ReclaimedAllocationWords567 = reclaimedAllocation
            };
        }
    }
}
