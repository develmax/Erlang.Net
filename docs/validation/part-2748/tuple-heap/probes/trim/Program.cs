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

// All offsets and origins are observed on real cells of this process.
static void InActor(ProcessContext c, object arena, string mode)
{
    var heap = Get(c, "TermHeap506");
    bool large = mode.StartsWith("shrink_");
    bool addRef = mode.EndsWith("_reference");
    bool permit = !(mode.EndsWith("_borrow") || mode.EndsWith("_pin_header") || mode.EndsWith("_pin_view") ||
         mode.EndsWith("_numeric") || mode.EndsWith("_pin_ref") || mode.EndsWith("_early"));
    if (mode.EndsWith("_pin_ref") || mode.EndsWith("_early") || mode.EndsWith("_strict"))
        addRef = true;
    if (large)
        Call(
            c,
            "ChangeMinimumHeap",
            A("min_heap_size"),
            I(610)
        );
    Call(heap, "EnsureInitialCapacity");
    if (large)
    {
        Call(
            heap,
            "CollectArena",
            true,
            ushort.MaxValue,
            0UL,
            4096UL,
            (0UL, 0, false)
        );
        Call(
            c,
            "ChangeMinimumHeap",
            A("min_heap_size"),
            I(233)
        );
    }
    using var frame = (IDisposable)Call(heap, "Enter")!;

    int Slot() => (int)Call(frame, "Reserve")!;

    TupleTerm Make(
        int slot,
        int words,
        Term item,
        object? slab = null
    ) =>
        (TupleTerm)Call(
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

    (BitString Value, int Slot) Binary(BitString value)
    {
        int s = Slot();

        return ((BitString)Call(
            frame,
            "AdoptGuestInto507",
            s,
            value
        )!, s);
    }

    (object Node, object Block, nint Address, nint Binary, nuint Next, nuint Origin, int Offset) Read(BitString value)
    {
        lock (Get(heap, "Gate"))
        {
            object?[] loc = [value, null];
            Check((bool)Call(heap, "TryGetResourceBitsDescriptor577", loc)!, "missing SubBits descriptor");
            object descriptor = loc[1]!;
            object node = Get(descriptor, "BinRef");
            object header = Get(node, "Block");
            object cells = Cells(Get(header, "Slab"));
            int offset = (int)Get(header, "AllocationOffset526");
            nint address = (nint)Get(node, "Address");
            Check(address == (nint)Call(
                cells,
                "RawAddress571",
                offset,
                3
            )!, "header address mismatch");
            nuint next = (nuint)Call(cells, "ReadNumeric556", offset + 2)!;
            object sub = Get(descriptor, "Block");
            nuint origin = (nuint)Call(Cells(Get(sub, "Slab")), "ReadNumeric556", (int)Get(sub, "AllocationOffset526") + 4)!;
            Check(origin == ((nuint)address | 2U), "wrong SubBits origin");

            return (node, header, address, (nint)Get(node, "Binary"), next, origin, offset);
        }
    }
    int firstWords = large ? 610 : 233;
    Check(Young(heap) == firstWords && Frags(heap) == 0, "initial capacity " + Ledger(arena));
    int hole = Slot();
    Make(hole, 4, I(5));
    byte[] bytes = Enumerable.Range(0, 512).Select(i => (byte)(i * 5)).ToArray();
    var first = Binary(new BitString(bytes));
    var alias = Binary(first.Value.SliceBits(8, 800));
    int gap = Slot();
    Make(gap, 5, I(6));
    var second = Binary((BitString)Call(first.Value, "DetachResourceView577")!);
    var original = Read(first.Value);
    var top = Read(second.Value);
    Check(
        original.Next == 0 && top.Next == (nuint)original.Address &&
          top.Address != original.Address && top.Binary == original.Binary &&
          Read(alias.Value).Node == original.Node,
        "invalid initial chain"
    );
    var retirement = (Task)Get(Get(original.Node, "OrdinaryBinary"), "Retired");
    ReferenceTerm? local = null;
    byte[]? snap = null;
    int extra = -1;
    if (addRef || mode.EndsWith("_numeric"))
    {
        extra = Slot();
        if (addRef)
        {
            var r = c.Runtime.MakeReference();
            local = (ReferenceTerm)Call(
                frame,
                "AdoptGuestInto507",
                extra,
                r
            )!;
            Check(Get(local, "OwnedStorage562") is not null, "no reference words");
            snap = ExternalTermFormat.Encode(local);
            Check(ExternalTermFormat.Encode(r).SequenceEqual(snap), "reference adoption changed identity");
        }
        else
            Call(
                frame,
                "AdoptGuestInto507",
                extra,
                new FloatTerm(3.5)
            );
    }
    int slot = Slot();
    var anchor = Make(slot, 34, alias.Value);
    var young = Storage(anchor);
    int fslot = -1;
    object? fragment = null;
    TupleTerm? live = null;
    if (!large)
    {
        fslot = Slot();
        fragment = Call(
            heap,
            "ReserveBifWords",
            255L,
            0L
        )!;
        live = Make(
            fslot,
            255,
            anchor,
            fragment
        );
    }
    Check((int)Get(Cells(young), "Length") == firstWords, "pre-extent");
    Call(frame, "Clear", hole);
    Call(frame, "Clear", gap);
    int beforeHeader = (int)Get(Cells(young), "RawHeaders526");
    int beforeRoots = (int)Get(Cells(young), "RootedTerms526");
    var gate = Get(heap, "Gate");
    lock (gate)
    {
        Check(!(bool)Call(
            Cells(young),
            "TryTrimYoung",
            heap,
            young,
            100
        )!, "forged young selection");
    }
    using var borrow = mode.EndsWith("_borrow") ? (IDisposable)Call(
        heap,
        "Borrow",
        frame,
        first.Value
    )! : null;
    if (mode.Contains("_pin_"))
    {
        object block = mode.EndsWith("_pin_header") ? original.Block : mode.EndsWith("_pin_ref") ? Get(local!, "OwnedStorage562") : Get(first.Value, "OwnedStorage577");
        lock (gate)
            Call(
                heap,
                "CaptureRawAddress571",
                block,
                0,
                (int)Get(block, "AllocationWords526")
            );
    }
    if (!mode.StartsWith("shared_", StringComparison.Ordinal))
    {
        Sweep(large ? 610UL : 376UL);
    }
    else
    {
        var charge = (ulong)Get(c, "SharedBinaryWords");
        Check(charge == 128UL, "independent BinRef overhead: " + charge);
        if (mode.EndsWith("_strict"))
        {
            permit = false;
            Sweep(252UL);
        }
        else
        {
            var budget = new MapTerm(new Dictionary<Term, Term>
            {
                [A("size")] = I(380),
                [A("kill")] = A("false"),
                [A("error_logger")] = A("false"),
                [A("include_shared_binaries")] = A("true")
            });
            Call(c, "ChangeMaximumHeap", budget);
            Call(
                c.Runtime,
                "CollectAtProcessSafePoint",
                c,
                true,
                0UL,
                true,
                false,
                false
            );
        }
        Check((ulong)Get(c, "SharedBinaryWords") == charge, "changed shared charge");
    }
    int afterWords = (int)Get(Cells(young), "Length");
    bool compacted = afterWords == (large ? 233 : 121);
    Console.WriteLine($"{mode} trim={compacted} before={firstWords} now={afterWords} young={Young(heap)} fragment={Frags(heap)} ledger={Ledger(arena)}");
    Check(compacted == permit, "unexpected trim outcome");
    Check(ReferenceEquals(Storage(anchor), young) && !Dead(young), "changed slab object");
    Check(Capacity(heap) == Young(heap) + Frags(heap), "capacity mismatch");
    Reject(() => Call(Cells(young), "ReturnToHeap"), "ordinary/trimmed heap marked as old");
    Check((int)Get(Cells(young), "RawHeaders526") == beforeHeader - 2, "header count");
    Check((int)Get(Cells(young), "RootedTerms526") == beforeRoots - 7, "handle count");
    Check(anchor.Items.All(t => ReferenceEquals(t, alias.Value)), "alias lost");
    if (!large)
        Check(live!.Items.All(t => ReferenceEquals(t, anchor)) && ReferenceEquals(Storage(live), fragment), "fragment ownership");
    if (permit)
        Check(Frags(heap) == 0 && Young(heap) == (large ? 233 : 376), "wrong young capacity");
    else
        Check(afterWords == firstWords && Frags(heap) == (large ? 0 : 255), "incorrect refusal");
    var a = Read(first.Value);
    var b = Read(second.Value);
    var v = Read(alias.Value);
    Check(a.Node == original.Node && a.Node == v.Node && b.Node == top.Node, "wrong node identity");
    Check(a.Next == 0 && b.Next == (nuint)a.Address && v.Address == a.Address, "corrupt chain");
    Check(a.Binary == original.Binary && b.Binary == top.Binary && !retirement.IsCompleted, "backing lost");
    Check(a.Offset == original.Offset - (permit ? 4 : 0) && b.Offset == top.Offset - (permit ? 9 : 0), "incorrect compaction offset");
    if (!permit)
        Check(a.Address == original.Address && b.Address == top.Address, "pinned header moved");
    Check(
        first.Value.ToArray().SequenceEqual(bytes) && second.Value.ToArray().SequenceEqual(bytes)
        && alias.Value.ToArray().SequenceEqual(bytes.Skip(1).Take(100)),
        "changed binary"
    );
    if (local != null)
        Check(
            ReferenceEquals(local, Call(frame, "Read", extra)) && ExternalTermFormat.Encode(local).SequenceEqual(snap!),
            "changed ordinary reference"
        );
    borrow?.Dispose();
    if (!large)
        Call(frame, "Clear", fslot);
    Call(frame, "Clear", slot);
    Call(frame, "Clear", first.Slot);
    Call(frame, "Clear", second.Slot);
    Sweep(4096);
    var only = Read(alias.Value);
    Check(only.Binary == original.Binary && only.Next == 0 && !retirement.IsCompleted, "alias-only lifetime");
    Check(alias.Value.ToArray().SequenceEqual(bytes.Skip(1).Take(100)), "slice content");
    if (local != null)
        Check(ExternalTermFormat.Encode(local).SequenceEqual(snap!), "changed on next major");
    if (extra >= 0)
        Call(frame, "Clear", extra);
    Call(frame, "Clear", alias.Slot);
    Sweep(4096);
    bool stale = false;
    try
    {
        _ = alias.Value.BitLength;
    }
    catch (ObjectDisposedException)
    {
        stale = true;
    }
    Check(stale, "stale slice did not retire");
    Check(retirement.IsCompleted, "backing did not retire");
    Console.WriteLine(mode + " PASS");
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
