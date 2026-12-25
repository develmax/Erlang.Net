using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var timeout = TimeSpan.FromSeconds(8);
var label = Term.Tuple(Term.A("worker"), Term.I(17));
var ready = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);
async ValueTask<Term> Worker(ProcessContext child)
{
    await runtime.Modules.Call(child, "proc_lib", "set_label", label);
    ready.SetResult(child.Self);
    return await child.ReceiveAsync(t => t, timeout) ?? throw new TimeoutException();
}
runtime.Modules.Register("probe", "worker", 0, (ctx, _) => Worker((ProcessContext)ctx));
runtime.Modules.Register("probe", "init", 0, async (ctx, _) =>
{
    var child = (ProcessContext)ctx;
    await runtime.Modules.Call(child, "proc_lib", "init_ack", child.Self);
    return await Worker(child);
});
var observer = runtime.Spawn(async c =>
{
    ValueTask<Term> Call(string m, string f, params Term[] a) => runtime.Modules.Call(c, m, f, a);
    async Task<TupleTerm> Counters() =>
        (TupleTerm)await Call("erlang", "statistics", Term.A("garbage_collection"));
    var before = await Counters();
    await Call("erlang","garbage_collect");
    var after = await Counters();
    if (before.Items is not [Integer c0, Integer w0, Integer z0] ||
        after.Items is not [Integer c1, Integer w1, Integer z1] ||
        c1.Value <= c0.Value || w1.Value < w0.Value || z0.Value != 0 || z1.Value != 0)
        throw new InvalidOperationException($"Invalid counters {before} {after}");
    var old = await Call("erlang", "system_flag", Term.A("min_heap_size"), Term.I(376));
    if (!old.Equals(Term.I(233))) throw new InvalidOperationException($"Default {old}");
    var node = await Call("erlang", "node");
    var policy = new MapTerm(new Dictionary<Term,Term>
    {
        [Term.A("size")] = Term.I(50000), [Term.A("kill")] = Term.A("false")
    });
    var opts = Term.List(Term.Tuple(Term.A("min_heap_size"), Term.I(512)),
        Term.Tuple(Term.A("fullsweep_after"), Term.I(7)), Term.Tuple(Term.A("max_heap_size"), policy));
    var fun = new FunctionTerm(new ExternalFunctionIdentity(Term.A("probe"), Term.A("worker"), 0), (ctx, _) => Worker((ProcessContext)ctx));
    foreach (var (m,f) in new[] { ("erlang","spawn_opt"), ("erlang","spawn_request"), ("proc_lib","spawn_opt"),
        ("proc_lib","start"), ("proc_lib","start_link"), ("proc_lib","start_monitor") })
    foreach (int arity in f.StartsWith("start", StringComparison.Ordinal) ? new[]{5} : new[]{2,3,4,5})
    {
        ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Term[] args = arity switch
        {
            2 => [fun,opts],
            3 => [node,fun,opts],
            4 => [Term.A("probe"),Term.A("worker"),Nil.Value,opts],
            _ when f is "spawn_opt" or "spawn_request" => [node,Term.A("probe"),Term.A("worker"),Nil.Value,opts],
            _ => [Term.A("probe"),Term.A("init"),Nil.Value,Term.I(5000),opts]
        };
        var result = await Call(m,f,args);
        var pid = await ready.Task.WaitAsync(timeout);
        if (f == "spawn_request")
        {
            var reply = Term.Tuple(Term.A("spawn_reply"),result,Term.A("ok"),pid);
            _ = await c.ReceiveAsync(t => t.Equals(reply) ? t : null, timeout) ?? throw new TimeoutException();
        }
        else if (!(f == "start_monitor" ? ((TupleTerm)result).Items[0] : result).Equals(pid))
            throw new InvalidOperationException($"PID {result}");
        string[] keys = ["parent","label","min_heap_size","fullsweep_after","max_heap_size","heap_size"];
        var info = await Call("erlang","process_info",pid,Cons.From(keys.Select(k => Term.A(k))));
        var fields = Cons.Items(info).Cast<TupleTerm>().Select(x => x.Items[1]).ToArray();
        if (!fields[0].Equals(c.Self) || !fields[1].Equals(label) || !fields[2].Equals(Term.I(610)) ||
            !fields[3].Equals(Term.I(7)) || fields[4] is not MapTerm max ||
            !max.TryGet(Term.A("size"),out var size) || !Term.I(50000).Equals(size) ||
            !max.TryGet(Term.A("kill"),out var kill) || !Term.A("false").Equals(kill))
            throw new InvalidOperationException($"Bad options {info}");
        var defaults = Cons.Items(await Call("erlang","process_info",pid)).Cast<TupleTerm>()
            .ToDictionary(x => ((Atom)x.Items[0]).Name, x => x.Items[1]);
        var gc = Cons.Items(defaults["garbage_collection"]).Cast<TupleTerm>()
            .ToDictionary(x => ((Atom)x.Items[0]).Name, x => x.Items[1]);
        if (!defaults["heap_size"].Equals(fields[5]) || !gc["min_heap_size"].Equals(fields[2]) ||
            !gc["fullsweep_after"].Equals(fields[3]))
            throw new InvalidOperationException("Default and explicit process_info differ");
        Console.WriteLine($"{m} {f} {arity} {fields[5]}");
        runtime.Send(pid, Term.A("stop"));
    }
    var prior = await Call("erlang","system_flag",Term.A("min_heap_size"),old);
    if (!prior.Equals(Term.I(376))) throw new InvalidOperationException($"Restored {prior}");
    return Term.A("ok");
});
var reason = await observer.Completion.WaitAsync(TimeSpan.FromSeconds(30));
if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());

var beam = BeamModule.Prepare(File.ReadAllBytes("artifacts/spawn-2731/heap_need.beam"));
runtime.Modules.Register("probe", "build", 1, (ctx, args) => beam.Invoke((ProcessContext)ctx, "build", args[0]));
var pressure = runtime.Spawn(async c =>
{
    foreach (int threshold in new[]{65535,0})
    foreach (int limit in new[]{300,465,466,467,608,609,610,611,612,613,1000})
    {
        var policy = new MapTerm(new Dictionary<Term, Term>
        {
            [Term.A("size")] = Term.I(limit), [Term.A("error_logger")] = Term.A("false")
        });
        var opts = Term.List(Term.A("monitor"),Term.Tuple(Term.A("fullsweep_after"),Term.I(threshold)),Term.Tuple(Term.A("max_heap_size"),policy));
        var pair = (TupleTerm)await runtime.Modules.Call(c,"erlang","spawn_opt",
            Term.A("probe"),Term.A("build"),Term.List(c.Self),opts);
        var down = await c.ReceiveAsync(t => t is TupleTerm {Items.Count: 5} msg &&
            msg.Items[1].Equals(pair.Items[1]) ? msg : null, timeout) ?? throw new TimeoutException();
        Console.WriteLine($"need {threshold} {limit} {down.Items[4]}");
    }
    await runtime.Modules.Call(c,"erlang","system_flag",Term.A("system_logger"),c.Self);
    foreach (int threshold in new[]{65535,0})
    {
        var limit = new MapTerm(new Dictionary<Term, Term>
        {
            [Term.A("size")] = Term.I(300), [Term.A("kill")] = Term.A("false")
        });
        var opts = Term.List(Term.A("monitor"),Term.Tuple(Term.A("fullsweep_after"),Term.I(threshold)),
            Term.Tuple(Term.A("max_heap_size"),limit));
        var pair = (TupleTerm)await runtime.Modules.Call(c,"erlang","spawn_opt",
            Term.A("probe"),Term.A("build"),Term.List(c.Self),opts);
        // Consume DOWN before reading the trace to exercise post-exit access.
        _ = await c.ReceiveAsync(t => t is TupleTerm {Items.Count: 5} msg &&
            msg.Items[1].Equals(pair.Items[1]) && msg.Items[4].Equals(Term.A("normal")) ? msg : null, timeout)
            ?? throw new TimeoutException();
        var notices = new List<Term>();
        while (await c.ReceiveAsync(t => t is TupleTerm {Items: [Atom { Name: "log" }, _, _, _, _]} log
            ? log : null, TimeSpan.FromMilliseconds(200)) is TupleTerm entry)
        {
            var args = Cons.Items(entry.Items[3]).ToArray();
            if (!args[0].Equals(pair.Items[0])) throw new InvalidOperationException("Wrong child");
            _ = args[7].ToString();
            var gc = Cons.Items(args[6]).Cast<TupleTerm>().ToDictionary(x => ((Atom)x.Items[0]).Name, x => x.Items[1]);
            notices.Add(Term.Tuple(args[2],gc["heap_block_size"],gc["heap_size"]));
        }
        Console.WriteLine($"warnings {threshold} {Cons.From(notices)}".Replace(", ",","));
    }
    return Term.A("ok");
});
reason = await pressure.Completion.WaitAsync(timeout);
if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
