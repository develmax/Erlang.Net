using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var rows = new List<Term>();
bool send = args.Contains("send");
int width = args.Contains("--width") ? int.Parse(args[Array.IndexOf(args, "--width") + 1]) : 2;
bool diagnostics = args.Contains("--heap");
var samples = new List<string>();
Pid recipient = null!;
int[] minima = [233, 233, 376, 610, 987];
int sent = 0;
int[] lengths = [0, 30, 31, 32, 33, 62, 63, 64, 65, 95, 96, 97, 1000];
async Task CheckSend(ProcessContext c)
{
    async Task<long> Snapshot()
    {
        var info = (TupleTerm)await runtime.Modules.Call(c, "erlang", "process_info", c.Self, Term.A("reductions"));
        return (long)((Integer)info.Items[1]).Value;
    }
    foreach (int length in lengths)
    {
        var message = Cons.From(Enumerable.Repeat<Term>(Term.A("hi"), length));
        long start = await Snapshot();
        long a = await Snapshot();
        await runtime.Modules.Call(c, "erlang", "!", recipient, message);
        long b = await Snapshot();
        await runtime.Modules.Call(c, "erlang", "send", recipient, message);
        long end = await Snapshot();
        Console.WriteLine($"copy {length} {b - a - (a - start)} {end - b - (a - start)}");
    }
}

var filter = new FunctionTerm(2, async (ctx, values) =>
{
    if (values[0] is MapTerm map && map.TryGet(Term.A("msg"), out var msg)
        && msg is TupleTerm { Items: [Atom { Name: "report" }, MapTerm body] }
        && body.TryGet(Term.A("report"), out var report) && report is Cons own)
    {
        if (diagnostics)
        {
            // An extra process_info call would itself change the reductions.
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            object Read(object source, string name)
                => source.GetType().GetProperty(name, flags)?.GetValue(source)
                    ?? throw new MissingMemberException(source.GetType().FullName, name);
            var heap = Read(ctx, "TermHeap506");
            var snapshot = Read(heap, "AllocationSnapshot567");
            samples.Add($"{Read(heap, "CapacityWords")}/{Read(snapshot, "SurvivorAllocationWords")}/{Read(snapshot, "OldAllocationWords")}");
        }
        if (send)
        {
            var c = (ProcessContext)ctx;
            // Sample after both report snapshots, while the recipient is still alive.
            if (++sent == 2 * minima.Length)
                await CheckSend(c);
            Term outgoing = width switch
            {
                0 => own.Head,
                2 => Term.Tuple(Term.A("report"), own.Head),
                _ => new TupleTerm(new[] { own.Head }.Concat(Enumerable.Repeat<Term>(Term.A("ok"), width - 1)))
            };
            await runtime.Modules.Call(c, "erlang", "send", recipient, outgoing);
        }
        else
            rows.Add(own.Head);
    }
    return Term.A("stop");
});
var timeout = TimeSpan.FromSeconds(10);
var parent = runtime.Spawn(c => runtime.Modules.Call(c, "logger", "add_primary_filter",
    Term.A("audit"), Term.Tuple(filter, Term.A("none"))));
if (!(await parent.Completion.WaitAsync(timeout)).Equals(Term.A("normal")))
    throw new InvalidOperationException("Cannot register logger filter");
foreach (int size in minima)
{
    var configure = runtime.Spawn(async c =>
    {
        await runtime.Modules.Call(c, "erlang", "system_flag", Term.A("min_heap_size"), Term.I(size));
        return Term.A("normal");
    });
    if (!(await configure.Completion.WaitAsync(timeout)).Equals(Term.A("normal")))
        throw new InvalidOperationException("Cannot configure heap");
    rows.Clear();
    samples.Clear();
    var observer = send ? runtime.Spawn(async c =>
    {
        for (int i = 0; i < 2; i++)
        {
            var report = await c.ReceiveAsync(t => t switch
            {
                Cons { Head: TupleTerm } list when width == 0 => list,
                TupleTerm { Items: [Atom { Name: "report" }, var row] } when width == 2 => row,
                TupleTerm tuple when tuple.Items.Count == width && tuple.Items[0] is Cons => tuple.Items[0],
                _ => null
            }, timeout);
            rows.Add(report ?? throw new TimeoutException("Missing report"));
        }
        return Term.A("normal");
    }) : parent;
    recipient = observer.Pid;
    var child = runtime.Spawn(c => runtime.Modules.Call(c, "proc_lib", "init_p",
        recipient, Nil.Value, Term.A("proc_lib"), Term.A("wake_up"),
        Term.List(Term.A("erlang"), Term.A("exit"), Term.List(Term.A("boom")))));
    var reason = await child.Completion.WaitAsync(timeout);
    if (!(await observer.Completion.WaitAsync(timeout)).Equals(Term.A("normal")))
        throw new InvalidOperationException("Observer failed");
    if (!reason.Equals(Term.A("boom")) || rows.Count != 2)
        throw new InvalidOperationException($"Unexpected {reason}, {rows.Count} reports");
    Term Field(Term row, string name) => Cons.Items(row).Cast<TupleTerm>()
        .Single(pair => pair.Items[0].Equals(Term.A(name))).Items[1];
    // Inspect the nested trace after both the sender and observer have exited.
    // A filter may keep the portable report beyond the lifetime of either heap.
    foreach (var row in rows)
    {
        if (Field(row, "error_info") is not TupleTerm
            { Items: [Atom { Name: "exit" }, Atom { Name: "boom" }, Cons trace] }
            || !Cons.Items(trace).Any(frame => frame is TupleTerm
                { Items: [Atom { Name: "proc_lib" }, Atom { Name: "wake_up" }, _, Cons] }))
            throw new InvalidOperationException("Lost nested exception or source location");
    }
    if (!Field(rows[0], "stack_size").Equals(Term.I(32)) || !Field(rows[1], "stack_size").Equals(Term.I(29)))
        throw new InvalidOperationException("Nested stack mismatch");
    if (diagnostics)
        Console.WriteLine($"heap {size} capacity/survivor/old {string.Join(" ", samples)}");
    Console.WriteLine($"{size} [{{{Field(rows[0],"reductions")},{Field(rows[0],"heap_size")}}},{{{Field(rows[1],"reductions")},{Field(rows[1],"heap_size")}}}]");
}
