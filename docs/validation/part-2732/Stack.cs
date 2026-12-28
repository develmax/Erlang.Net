using Erlang;
using Erlang.Compiler;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var timeout = TimeSpan.FromSeconds(8);
var beam = BeamModule.Prepare(File.ReadAllBytes("artifacts/stack-2732/heap_need.beam"));
runtime.Modules.Register("probe", "build", 1, (ctx, args) => beam.Invoke((ProcessContext)ctx, "build", args[0]));
runtime.Modules.Register("probe", "pair", 2, (ctx, args) => beam.Invoke((ProcessContext)ctx, "pair", args[0],args[1]));
var pressure = runtime.Spawn(async c =>
{
    foreach (var name in new[]{"wait","nested","caught","guarded","both","recovered"})
    {
        var child = runtime.Spawn(owner => beam.Invoke(owner,name,c.Self));
        ValueTask<Term> Info(string key) => runtime.Modules.Call(c,"erlang","process_info",child.Pid,Term.A(key));
        while (!(await Info("status")).Equals(Term.Tuple(Term.A("status"),Term.A("waiting"))))
        {
            if (child.Completion.IsCompleted) throw new InvalidOperationException((await child.Completion).ToString());
            await Task.Delay(1,c.Cancellation);
        }
        var stack = ((TupleTerm)await Info("stack_size")).Items[1];
        var gc = ((TupleTerm)await Info("garbage_collection_info")).Items[1];
        if (!Cons.Items(gc).Contains(Term.Tuple(Term.A("stack_size"),stack))) throw new InvalidOperationException("Stack mismatch");
        var level = ((TupleTerm)await Info("catchlevel")).Items[1];
        Console.WriteLine($"{name} {stack} {level}");
        runtime.Send(child.Pid,Term.A("go"));
        var reason = await child.Completion.WaitAsync(timeout);
        if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
    }
    const string query = "erlang:process_info(self(),catchlevel)";
    foreach (var source in new[]{
        query,
        $"catch {query}",
        $"catch (try {query} catch _:_ -> failed end)",
        $"try throw(a) catch throw:a -> {query} end",
        $"try {query} after ok end"})
    {
        var expression = new Parser(source).ParseExpression();
        Semantics.Validate(expression);
        var result = await Execution.EvaluateAsync(expression,c);
        Console.WriteLine($"source {((TupleTerm)result).Items[1]}");
    }
    await runtime.Modules.Call(c,"erlang","system_flag",Term.A("system_logger"),c.Self);
    foreach (int threshold in new[]{65535,0})
    foreach (string target in new[]{"build","pair"})
    {
        var limit = new MapTerm(new Dictionary<Term, Term>
        {
            [Term.A("size")] = Term.I(300), [Term.A("kill")] = Term.A("false")
        });
        var opts = Term.List(Term.A("monitor"),Term.Tuple(Term.A("fullsweep_after"),Term.I(threshold)),
            Term.Tuple(Term.A("max_heap_size"),limit));
        var pair = (TupleTerm)await runtime.Modules.Call(c,"erlang","spawn_opt",
            Term.A("probe"),Term.A(target),target=="build" ? Term.List(c.Self) : Term.List(c.Self,c.Self),opts);
        // Consume DOWN before draining the warning messages.
        _ = await c.ReceiveAsync(t => t is TupleTerm {Items.Count: 5} msg &&
            msg.Items[1].Equals(pair.Items[1]) && msg.Items[4].Equals(Term.A("normal")) ? msg : null, timeout)
            ?? throw new TimeoutException();
        var notices = new List<Term>();
        while (await c.ReceiveAsync(t => t is TupleTerm {Items: [Atom { Name: "log" }, _, _, _, _]} log
            ? log : null, TimeSpan.FromMilliseconds(200)) is TupleTerm entry)
        {
            var args = Cons.Items(entry.Items[3]).ToArray();
            if (!args[0].Equals(pair.Items[0])) throw new InvalidOperationException("Wrong child");
            _ = Cons.Items(args[7]).ToArray();
            var gc = Cons.Items(args[6]).Cast<TupleTerm>().ToDictionary(x => ((Atom)x.Items[0]).Name, x => x.Items[1]);
            notices.Add(Term.Tuple(args[2],gc["heap_block_size"],gc["heap_size"],gc["stack_size"]));
        }
        Console.WriteLine($"{target} {threshold} {Cons.From(notices)}".Replace(", ",","));
    }
    return Term.A("ok");
});
var outcome = await pressure.Completion.WaitAsync(timeout);
if (!outcome.Equals(Term.A("normal"))) throw new InvalidOperationException(outcome.ToString());
