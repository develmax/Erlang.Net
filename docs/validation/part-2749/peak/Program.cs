using System.Text.Json;
using Erlang;
using static Erlang.Term;

var rows = new List<object>();
foreach (int used in new[] { 226, 224, 225, 229, 230 })
    await Add(used);

await Add(226, need: 4);
await Add(226, kill: false);
await Add(226, mature: false);
foreach (int limit in new[] { 611, 612, 835, 845 })
    await Add(226, limit: limit);

foreach (int used in new[] { 224, 225, 226, 229, 230 })
    await Add(used, need: 1, bare: false);
await Add(226, bare: false);
await Add(226, registers: 0);
await Add(229, registers: 0);
await Add(226, log: true);

using var stream = File.Open(args[0], FileMode.CreateNew, FileAccess.Write);
JsonSerializer.Serialize(stream, rows, new JsonSerializerOptions { WriteIndented = true });

async Task Add(
    int used,
    ulong need = 0,
    int limit = 500,
    bool kill = true,
    bool mature = true,
    bool bare = true,
    int registers = 3,
    bool log = false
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
    object? before = null;
    object? duringCancel = null;
    object? after = null;

    long OldWords() => runtime.HeapStorage.CaptureWindow()
        .Where(s => s.Type == PromotionNames.OldHeap).Sum(s => (long)s.Bytes) / IntPtr.Size;

    var actor = runtime.Spawn(async context =>
    {
        owner = context;
        var heap = context.TermHeap506;
        heap.EnsureInitialCapacity();
        using var roots = heap.Enter();

        void TupleWords(int count) =>
            roots.CreateTupleInto507(roots.Reserve(), Enumerable.Repeat<Term>(I(42), count - 1).ToArray());

        TupleWords(100);
        if (mature)
            await runtime.CollectManagedPressure(context, true);

        TupleWords(used - 100);
        context.ChangeMaximumHeap(new MapTerm([
            new(A(PromotionNames.Limit), I(limit)),
            new(A(PromotionNames.Kill), CoreModules.Boolean(kill)),
            new(A(PromotionNames.ErrorLogger), CoreModules.Boolean(log))
        ]));
        await using var words = new ProcessWordExecution(context.OwnedWords504);
        using var state = new BeamRegisterState(words, context);
        using var operation = state.EnterWordOperation();
        state.Allocate(registers);
        long baseline = heap.GenerationSnapshot508.CompletedCollections;

        object Snapshot()
        {
            var occupied = heap.AllocationSnapshot(excludeLocations: true);

            return new
            {
                Capacity = heap.CapacityWords,
                Reserved = context.OwnedWords504.Snapshot.ReservedWords,
                OldSlab = OldWords(),
                Mature = occupied.SurvivorAllocationWords,
                Young = occupied.NurseryAllocationWords,
                Old = occupied.OldAllocationWords,
                Collections = heap.GenerationSnapshot508.CompletedCollections - baseline
            };
        }

        before = Snapshot();
        using var callback = context.Cancellation.Register(() => duringCancel = Snapshot());
        try
        {
            runtime.CheckBeamHeap(context, need, bare);
        }
        finally
        {
            after = Snapshot();
        }

        return Nil.Value;
    });
    var exit = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(10));
    if (owner is null)
        throw new InvalidOperationException(PromotionNames.MissingWorker);

    await owner.OwnedTermRetirement506.WaitAsync(TimeSpan.FromSeconds(10));
    rows.Add(new
    {
        used,
        need,
        limit,
        kill,
        mature,
        bare,
        registers,
        log,
        before,
        duringCancel,
        after,
        result = exit.ToString(),
        retiredOldWords = OldWords()
    });
}
