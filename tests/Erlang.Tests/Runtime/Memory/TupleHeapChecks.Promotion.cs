using static Erlang.Term;
using static Erlang.Tests.TupleHeapNames;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static partial class TupleHeapChecks
{
    internal static async Task Promotion()
    {
        // The implicit continuation and a one-word request in an
        // allocated frame cross the same boundary with three Y slots.
        foreach (bool bare in new[] { false, true })
        {
            await ProbePromotion(
                224,
                500,
                bare,
                rejected: false
            );
            await ProbePromotion(
                225,
                500,
                bare,
                rejected: true
            );
            await ProbePromotion(
                226,
                834,
                bare,
                rejected: true
            );
            await ProbePromotion(
                226,
                835,
                bare,
                rejected: false
            );
            await ProbePromotion(
                226,
                845,
                bare,
                rejected: false
            );
            await ProbePromotion(
                226,
                500,
                bare,
                rejected: false,
                kill: false
            );
            await ProbePromotion(
                226,
                500,
                bare,
                rejected: true,
                mature: false
            );
        }
    }

    private static async Task ProbePromotion(
        int used,
        int limit,
        bool bare,
        bool rejected,
        bool kill = true,
        bool mature = true
    )
    {
        var options = new ProcessRuntimeOptions
        {
            OwnedTermsPilot506 = true,
            DirtyCpuSchedulerCount = 1,
            DirtyIoSchedulerCount = 1
        };
        await using var runtime = new ProcessRuntime(options);
        ProcessContext? owner = null;
        bool sampled = false;
        bool cancelled = false;
        bool allocation = false;
        long capacity = 0;
        long delta = 0;
        var actor = runtime.Spawn(async c =>
        {
            owner = c;
            var heap = c.TermHeap506;
            heap.EnsureInitialCapacity();
            using var roots = heap.Enter();

            void AllocateTuple(int words)
                => roots.CreateTupleInto507(roots.Reserve(), Enumerable.Repeat<Term>(I(42), words - 1).ToArray());

            AllocateTuple(100);
            if (mature)
                await runtime.CollectManagedPressure(c, true);
            AllocateTuple(used - 100);
            c.ChangeMaximumHeap(new MapTerm([
                new(A(Budget.Size), I(limit)),
                new(A(Arena.Kill), CoreModules.Boolean(kill)),
                new(A(Budget.Logger), A(Budget.False))
            ]));
            await using var words = new ProcessWordExecution(c.OwnedWords504);
            using var registers = new BeamRegisterState(words, c);
            using var operation = registers.EnterWordOperation();
            registers.Allocate(3);
            long baseline = heap.GenerationSnapshot508.CompletedCollections;
            ulong request = bare ? 0UL : 1UL;
            if (heap.CapacityWords != FirstHeap || c.OwnedWords504.Snapshot.ReservedWords != 3
                || c.StackWords(0) != 1)
                throw new InvalidOperationException(PromotionFailure);

            void Sample()
            {
                capacity = heap.CapacityWords;
                delta = heap.GenerationSnapshot508.CompletedCollections - baseline;
                allocation = runtime.HeapStorage.CaptureWindow().Any(s => s.Type == AllocatorGatherNames.OldHeapType);
                sampled = true;
            }

            // Inspect the actual allocator before retirement frees the
            // rejected worker. An exit reason alone misses an empty slab.
            using var callback = c.Cancellation.Register(() =>
            {
                cancelled = true;
                Sample();
            });
            runtime.CheckBeamHeap(c, request, bare);
            Sample();

            return Nil.Value;
        });
        var exit = await actor.Completion.WaitAsync(Deadline);
        if (owner is null)
            throw new InvalidOperationException(PromotionFailure);
        await owner.OwnedTermRetirement506.WaitAsync(Deadline);
        bool committed = !rejected && used > 224;
        var expected = A(rejected ? Arena.Killed : Guard.Normal);
        if (!sampled || cancelled != rejected || !exit.Equals(expected)
            || delta != (committed ? 1 : 0) || allocation != committed
            || capacity != (committed ? FirstHeap + 376 : FirstHeap)
            || runtime.HeapStorage.CaptureWindow().Any(s => s.Type == AllocatorGatherNames.OldHeapType))
            throw new InvalidOperationException(
                $"{PromotionFailure} {used} {limit} {bare} {mature} {kill} {exit} {capacity} {delta} {allocation}"
            );
    }
}
