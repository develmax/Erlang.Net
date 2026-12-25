using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(1);
OtpModules.Register(runtime.Modules);
var stacks = new List<Term>();
var filter = new FunctionTerm(2, (_, values) =>
{
    if (values[0] is MapTerm map && map.TryGet(Term.A("msg"), out var msg)
        && msg is TupleTerm { Items: [Atom { Name: "report" }, MapTerm body] }
        && body.TryGet(Term.A("report"), out var report) && report is Cons own)
        stacks.Add(Cons.Items(own.Head).Cast<TupleTerm>()
            .Single(pair => pair.Items[0].Equals(Term.A("stack_size"))).Items[1]);
    return ValueTask.FromResult<Term>(Term.A("stop"));
});
var actor = runtime.Spawn(async c =>
{
    await runtime.Modules.Call(c, "logger", "add_primary_filter",
        Term.A("audit"), Term.Tuple(filter, Term.A("none")));
    ValueTask<Term> Stack() => runtime.Modules.Call(c, "erlang", "process_info", c.Self, Term.A("stack_size"));
    var before = await Stack();
    for (int i = 0; i < 256; i++)
    {
        try
        {
            await runtime.Modules.Call(c, "proc_lib", "wake_up", Term.A("erlang"),
                Term.A("exit"), Term.List(Term.A("boom")));
            throw new InvalidOperationException("Expected process exit");
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A("boom")))
        {
            var heap = await runtime.Modules.Call(c, "erlang", "process_info", c.Self, Term.A("heap_size"));
            if (!heap.Equals(Term.Tuple(Term.A("heap_size"), Term.I(376))))
                throw new InvalidOperationException($"Unexpected heap after report {i + 1} - {heap}");
            if (!before.Equals(await Stack()))
                throw new InvalidOperationException("Leaked managed stack");
        }
    }
    return Term.A("normal");
});
var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(30));
if (!reason.Equals(Term.A("normal")) || stacks.Count != 256 || stacks.Any(size => !size.Equals(Term.I(27))))
    throw new InvalidOperationException($"Unexpected completion {reason}, reports {stacks.Count}");
Console.WriteLine("256 caught exits, heap stable at 376 words, stack restored after every report");
