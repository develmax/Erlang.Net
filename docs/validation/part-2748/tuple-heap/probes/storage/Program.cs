using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang;
using static Erlang.Term;

const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

static object? Prop(object x, string name) => (x.GetType().GetProperty(name, F) ?? throw new MissingMemberException(x.GetType().Name, name)).GetValue(x);

static object Get(object x, string name) => Prop(x, name) ?? throw new NullReferenceException(name);

static object? Call(object o, string name, params object?[] args)
{
    var candidates = o.GetType().GetMethods(F).Where(x => x.Name == name && x.GetParameters().Length == args.Length).ToArray();
    if (candidates.Length != 1)
        throw new MissingMethodException(o.GetType().Name, name);
    var m = candidates[0];
    try
    {
        return m.Invoke(o, args);
    }
    catch (TargetInvocationException e)
    {
        ExceptionDispatchInfo.Capture(e.InnerException!).Throw();
        throw;
    }
}

static void Check(bool value, string where)
{
    if (!value) throw new InvalidDataException(where);
}

static void Reject(Action operation, string kind)
{
    try
    {
        operation();
    }
    catch (InvalidOperationException)
    {
        return;
    }
    throw new InvalidDataException("improper accept " + kind);
}

static object Storage(TupleTerm x) => Get(x.Items, "Slab");

static object Cells(object slab) => Get(slab, "Cells");

static bool Dead(object slab) => (bool)Get(Cells(slab), "Disposed526");

static long Capacity(object heap) => (long)Get(heap, "CapacityWords");

static long Frags(object heap) => (long)Get(heap, "BifFragmentCapacity");

static long Young(object heap) => (long)Get(heap, "YoungCapacityWords");

static string Ledger(object arena) => string.Join(
    ",",
    ((Array)Call(arena, "CaptureWindow")!).Cast<object>()
    .Select(row => $"{Get(row, "Type")}:{(ulong)Get(row, "Bytes") / (ulong)IntPtr.Size}:" +
                  (Prop(row, "Carrier") is null ? "dedicated" : "pooled")).OrderBy(x => x)
);

// Exercise both constrained and copying paths with identical root shapes.
static void InActor(ProcessContext c, object arena, string mode)
{
    var heap = Get(c, "TermHeap506");
    Call(heap, "EnsureInitialCapacity");
    using var frame = (IDisposable)Call(heap, "Enter")!;

    int Slot() => (int)Call(frame, "Reserve")!;

    TupleTerm Make(
        int slot,
        int words,
        Term item,
        object? slab = null
    ) => (TupleTerm)Call(
        frame,
        "CreateSnapshotTuple",
        slot,
        Enumerable.Repeat(item, words - 1).ToArray(),
        slab
    )!;

    void Sweep(
        ulong limit,
        ulong request = 0,
        bool major = true,
        ulong old = 0
    ) => Call(
        heap,
        "CollectArena",
        major,
        ushort.MaxValue,
        old,
        limit,
        (request, 0, false)
    );
    Check(Young(heap) == 233 && Frags(heap) == 0, "initial capacity " + Ledger(arena));
    if (mode.StartsWith("process"))
    {
        var actorRuntime = c.Runtime;
        int slot = Slot();
        var held = Make(slot, 160, I(77));
        int budget = mode == "process_full" ? 610 : 580;
        var limit = new MapTerm(new Dictionary<Term, Term>
        {
            [A("size")] = I(budget),
            [A("kill")] = A("true"),
            [A("error_logger")] = A("false")
        });
        Call(c, "ChangeMaximumHeap", limit);
        Call(
            actorRuntime,
            "CheckBeamHeap",
            c,
            130UL,
            true
        );
        long afterGC = Young(heap);
        string firstGC = Ledger(arena);
        var target = Make(Slot(), 130, held);
        long after130 = Young(heap);
        long free = (long)Get(heap, "YoungFreeWords");
        var before = Call(heap, "BeginBifAllocation")!;
        var fragment = Call(
            heap,
            "ReserveBifWords",
            80L,
            0L
        );
        var more = Make(
            Slot(),
            80,
            target,
            fragment
        );
        Call(
            actorRuntime,
            "FinishBifAllocation",
            c,
            before,
            true
        );
        Call(
            actorRuntime,
            "CheckMaximumHeap",
            c,
            false,
            0UL,
            null
        );
        long after80 = Young(heap);
        Check(
            ReferenceEquals(more.Items[0], target) && ReferenceEquals(target.Items[0], held) && held.Items[0].Equals(I(77)),
            "lost process data"
        );
        Console.WriteLine($"{mode} policy={budget} afterGC={afterGC} after130={after130} free={free} Fragment80={fragment != null} after80={after80} peak={Call(
            c,
            "PlanCollection",
            true,
            0UL
        )} before={firstGC} final={Ledger(arena)}");

        return;
    }
    if (mode.StartsWith("pressure"))
    {
        int slot = Slot();
        var held = Make(slot, 160, I(77));
        ulong budget = mode == "pressure_full" ? 610UL : 466UL;
        var result = Call(
            heap,
            "CollectArena",
            true,
            ushort.MaxValue,
            0UL,
            budget,
            (130UL, 0, false)
        )!;
        int cost = (int)Get(result, "CollectionReductions");
        long afterGC = Young(heap);
        string firstGC = Ledger(arena);
        var target = Make(Slot(), 130, held);
        long after130 = Young(heap);
        long free = (long)Get(heap, "YoungFreeWords");
        var fragment = Call(
            heap,
            "ReserveBifWords",
            82L,
            0L
        );
        var more = Make(
            Slot(),
            82,
            target,
            fragment
        );
        long after82 = Young(heap);
        Check(
            ReferenceEquals(more.Items[0], target) && ReferenceEquals(target.Items[0], held) && held.Items[0].Equals(I(77)),
            "lost pressure data"
        );
        Console.WriteLine($"{mode} policy={budget} GC={afterGC} cost={cost} after130={after130} free={free} Fragment82={fragment != null} after82={after82} before={firstGC} final={Ledger(arena)}");

        return;
    }
    if (mode == "exact" || mode == "prior_old" || mode == "empty")
    {
        int slot = Slot();
        var held = Make(slot, 160, I(1));
        int count = mode == "exact" ? 377 : 240;
        if (mode == "prior_old")
            Call(heap, "SetPromotionSpace", 38UL);
        var slab = Call(
            heap,
            "ReserveBifWords",
            (long)count,
            0L
        )!;
        int resultSlot = Slot();
        var pair = Make(
            resultSlot,
            count,
            held,
            slab
        );
        if (mode == "empty")
            Call(frame, "Clear", resultSlot);
        Sweep(mode == "prior_old" ? 648UL : 610UL);
        if (mode == "exact")
        {
            Check(
                Young(heap) == 610 && Frags(heap) == 0 && ReferenceEquals(Storage(pair), slab) && !Dead(slab) && !((bool)Get(slab, "BifFragment")),
                "exact fit"
            );
            Check(pair.Items.All(t => ReferenceEquals(t, held)), "missing alias on exact fit");
        }
        else if (mode == "prior_old")
        {
            Check(
                Frags(heap) == 240 && ReferenceEquals(Storage(pair), slab) && (bool)Get(slab, "BifFragment"),
                "old generation leaked into extension"
            );
            Check(Ledger(arena).Contains("old_heap:38:"), "lost old generation");
        }
        else
        {
            Check(Frags(heap) == 0 && Dead(slab) && (int)Get(Cells(slab), "RootedTerms526") == 0, "lost empty source");
            Check(ReferenceEquals(held, Call(frame, "Read", slot)), "lost retained anchor");
        }
        Console.WriteLine($"{mode} PASS {Ledger(arena)}");

        return;
    }
    if (mode == "old")
    {
        int xslot = Slot();
        var x = Make(xslot, 12, I(6));
        Sweep(4096);
        Sweep(
            4096,
            0,
            false,
            38
        );
        var old = Storage(x);
        Check(Ledger(arena).Contains("old_heap:38:"), "missing old " + Ledger(arena));
        Reject(() => Call(old, "AbsorbFragment", heap), "old absorption");
        Call(heap, "SetPromotionSpace", 0UL);
        Check(Ledger(arena).Contains("heap:38:") && !Ledger(arena).Contains("old_heap:"), "failure of old -> heap");
        Reject(() => Call(Cells(old), "ReturnToHeap"), "double old return");
        Check(ReferenceEquals(x, Call(frame, "Read", xslot)) && x.Items.All(t => t.Equals(I(6))), "lost old data");
        Console.WriteLine(mode + " PASS " + Ledger(arena));

        return;
    }
    int bs = Slot();
    Call(
        frame,
        "Set",
        bs,
        new BitString(Enumerable.Range(0, 512).Select(i => (byte)i).ToArray())
    );
    var bytes = (BitString)Call(frame, "Read", bs)!;
    var ax = Slot();
    var anchor = Make(ax, 158, bytes);
    var anchorBefore = Storage(anchor);
    var bl = Slot();
    int words = mode is "multi" or "partial" or "partial_copy" ? 120 : 240;

    object Fragment(int length) => Call(
        heap,
        "ReserveBifWords",
        (long)length,
        0L
    ) ?? throw new InvalidDataException("not a fragment");
    var first = Fragment(mode == "multi" ? 120 : 240);
    var live = Make(
        bl,
        words,
        anchor,
        first
    );
    if (mode == "multi")
        Make(
            Slot(),
            120,
            anchor,
            Fragment(120)
        );
    else if (words == 120)
    {
        int dead = Slot();
        Make(
            dead,
            120,
            anchor,
            first
        );
        Call(frame, "Clear", dead);
    }
    Check(Capacity(heap) == 473 && Frags(heap) == 240 && (bool)Get(first, "BifFragment"), "unexpected layout " + Ledger(arena));
    var youngBefore = Ledger(arena);
    Reject(() => Call(Cells(first), "ReturnToHeap"), "ordinary old return for BIF");
    Reject(() => Call(first, "AbsorbFragment", heap), "arbitrary BIF absorption");
    lock (Get(heap, "Gate"))
    {
        Reject(() => Call(first, "AbsorbFragment", heap), "no evacuation selector");
        Reject(() => Call(anchorBefore, "AbsorbFragment", heap), "arbitrary heap absorption");
    }
    Check(youngBefore == Ledger(arena), "ledger changed on rejection");
    using var borrow = mode == "borrow" ? (IDisposable)Call(
        heap,
        "Borrow",
        frame,
        live
    )! : null;
    ulong cap = mode switch
    {
        "low" => 609,
        "move" or "partial_copy" => 850,
        "full" => 1083,
        "partial" => 849,
        _ => 610
    };
    Sweep(cap, mode == "request" ? 1UL : 0UL);
    var span = Ledger(arena);
    Console.WriteLine(mode + " ledger " + span);
    Check(ReferenceEquals(live, Call(frame, "Read", bl)) && ReferenceEquals(anchor, Call(frame, "Read", ax)), "root replaced");
    Check(live.Items.Count == words - 1 && live.Items.All(x => ReferenceEquals(x, anchor)), "tuple alias");
    Check(
        anchor.Items.All(x => ReferenceEquals(x, bytes)) && ExternalTermFormat.Encode(bytes).SequenceEqual(ExternalTermFormat.Encode(new BitString(Enumerable.Range(0, 512).Select(i => (byte)i).ToArray()))),
        "binary changed"
    );
    if (mode == "absorb")
    {
        Check(ReferenceEquals(first, Storage(live)) && !Dead(first) && !(bool)Get(first, "BifFragment"), "no absorption");
        Check(Frags(heap) == 0 && Young(heap) == 610 && span.Contains("heap:240:") && span.Contains("heap:137:"), "incorrect absorption " + span);
        Reject(() => Call(Cells(first), "ReturnToHeap"), "absorbed slab as old");
        Check((int)Get(Cells(first), "RootedTerms526") == 239, "changed handle count");
    }
    else if (mode is "move" or "partial_copy" or "full")
    {
        Check(!ReferenceEquals(first, Storage(live)) && Dead(first), "no move");
        Check((int)Get(Cells(first), "RootedTerms526") == 0, "source handles remain");
        Check(Young(heap) == 610 && Frags(heap) == 0, "move capacity");
        if (mode != "full")
        {
            Check(ReferenceEquals(anchorBefore, Storage(anchor)), "young replaced");
            Check((int)Get(Cells(Storage(live)), "RootedTerms526") == words - 1, "target handles");
            Check((int)Get(Cells(Storage(live)), "RawHeaders526") == 1, "target header");
        }
    }
    else
        Check(
            Frags(heap) == 240 && ReferenceEquals(first, Storage(live)) && (bool)Get(first, "BifFragment"),
            "rejected transition did not preserve fragment"
        );
    if (mode == "borrow")
        borrow!.Dispose();
    Call(frame, "Clear", bl);
    if (mode is "move" or "partial_copy")
    {
        Sweep(610);
        Sweep(610);
        Check(
            Young(heap) == 233 && !span.Equals(Ledger(arena)) && ReferenceEquals(anchorBefore, Storage(anchor)),
            "empty extension shrink " + Ledger(arena)
        );
    }
    Sweep(4096);
    Check(
        anchor.Items.All(x => ReferenceEquals(x, bytes)) && ReferenceEquals(Call(frame, "Read", ax), anchor),
        "lost alias after later GC"
    );
    Console.WriteLine(mode + " PASS " + Ledger(arena));
}

if (args.Length == 0) throw new ArgumentException(nameof(args));
int passed = 0;
foreach (bool pooled in new[] { false, true })
    foreach (string mode in args)
    {
        var options = new ProcessRuntimeOptions();
        typeof(ProcessRuntimeOptions).GetProperty("OwnedTermsPilot506", F)!.SetValue(options, true);
        object arena;
        Exception? failure = null;
        await using (var runtime = new ProcessRuntime(options))
        {
            arena = Get(runtime, "HeapStorage");
            if (pooled)
                Call(arena, "Activate", 256000UL);
            var actor = runtime.Spawn(c =>
            {
                try
                {
                    InActor(c, arena, mode);
                }
                catch (Exception e)
                {
                    failure = e;
                }

                return ValueTask.FromResult<Term>(Nil.Value);
            });
            Term exit = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(15));
            Check(exit.Equals(A("normal")), "actor exit");
        }
        if (failure != null)
        {
            Console.WriteLine(mode + " FAILED " + failure);
            continue;
        }
        Check(Ledger(arena) == "" && (int)Get(arena, "LiveCarriers") == 0, "retained span after runtime shutdown " + Ledger(arena));
        passed++;
    }

Console.WriteLine($"SUMMARY {passed}/{args.Length * 2} cleared every span");

return passed == args.Length * 2 ? 0 : 1;
