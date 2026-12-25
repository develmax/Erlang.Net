using System.Reflection;
using Erlang;
using Erlang.Otp;

var deadline = TimeSpan.FromSeconds(10);
var keys = "pid registered_name process_label initial_call current_function ancestors message_queue_len links trap_exit status heap_size stack_size reductions current_stacktrace".Split(' ');
Term Field(Term entry, string key)
{
    if (entry is not TupleTerm { Items: [Atom { Name: "neighbour" }, var info] })
        throw new InvalidDataException(entry.ToString());
    var fields = Cons.Items(info).Cast<TupleTerm>().ToArray();
    if (!fields.Select(x => ((Atom)x.Items[0]).Name).SequenceEqual(keys))
        throw new InvalidDataException(info.ToString());
    return fields[Array.IndexOf(keys, key)].Items[1];
}

async Task<List<Term>> Observe(ProcessRuntime runtime, bool ownReport = false)
{
    var reports = new List<Term>();
    var filter = new FunctionTerm(2, (_, values) =>
    {
        if (values[0] is MapTerm map && map.TryGet(Term.A("msg"), out var msg)
            && msg is TupleTerm { Items: [Atom { Name: "report" }, MapTerm body] }
            && body.TryGet(Term.A("report"), out var report) && report is Cons own)
            reports.Add(ownReport ? own.Head : Cons.Items(own.Tail).Single());
        return ValueTask.FromResult<Term>(Term.A("stop"));
    });
    var setup = runtime.Spawn(c => runtime.Modules.Call(c, "logger", "add_primary_filter",
        Term.A("audit"), Term.Tuple(filter, Term.A("none"))));
    if (!(await setup.Completion.WaitAsync(deadline)).Equals(Term.A("normal")))
        throw new InvalidOperationException("Logger filter failed");
    return reports;
}

ValueTask<Term> Crash(ProcessContext c) =>
    c.Runtime.Modules.Call(c, "proc_lib", "wake_up", Term.A("erlang"), Term.A("exit"), Term.List(Term.A("boom")));

foreach (var (count, trap, cycle) in new[] { (3,0,false), (18,0,false), (4,2,false), (3,0,true) })
{
    await using var runtime = new ProcessRuntime(2);
    OtpModules.Register(runtime.Modules);
    var reports = await Observe(runtime);
    var chain = new List<Pid>();
    var root = runtime.Spawn(async c =>
    {
        chain.Add(c.Self);
        for (int i = 1; i <= count; i++)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int id = i;
            Pid target = chain[^1];
            var child = runtime.Spawn(async ctx =>
            {
                if (id == trap)
                    await runtime.Modules.Call(ctx, "erlang", "process_flag", Term.A("trap_exit"), Term.A("true"));
                ctx.Dictionary[Term.A("$process_label")] = Term.I(id);
                ctx.Dictionary[Term.A("$ancestors")] = Term.List(target);
                ctx.Dictionary[Term.A("$initial_call")] = Term.Tuple(Term.A("sample"), Term.A("worker"), Term.I(1));
                runtime.Link(ctx, target);
                if (cycle && id == count)
                    runtime.Link(ctx, chain[1]);
                runtime.Send(ctx.Self, Term.A("private"));
                ready.SetResult();
                return await ctx.ReceiveAsync<Term>(_ => null) ?? Nil.Value;
            });
            await ready.Task.WaitAsync(deadline);
            chain.Add(child.Pid);
        }
        return await Crash(c);
    });
    var reason = await root.Completion.WaitAsync(deadline);
    if (!reason.Equals(Term.A("boom")))
        throw new InvalidOperationException(reason.ToString());
    var neighbours = Cons.Items(reports.Single()).ToArray();
    foreach (var entry in neighbours)
    {
        int id = chain.FindIndex(pid => pid.Equals(Field(entry, "pid")));
        if (id <= 0 || !Field(entry, "process_label").Equals(Term.I(id))
            || !Field(entry, "ancestors").Equals(Term.List(chain[id - 1]))
            || !Field(entry, "trap_exit").Equals(Term.A("false"))
            || !Field(entry, "registered_name").Equals(Nil.Value)
            || !Field(entry, "message_queue_len").Equals(Term.I(1))
            || !Field(entry, "initial_call").Equals(Term.Tuple(Term.A("sample"), Term.A("worker"), Term.List(Term.A("Argument__1")))))
            throw new InvalidDataException(entry.ToString());
    }
    Console.WriteLine($"{count} {trap} {cycle.ToString().ToLowerInvariant()} [{string.Join(",", neighbours.Select(x => Field(x, "process_label")))}]");
}

foreach (bool visible in new[] { false, true })
{
    await using var a = new Endpoint();
    await using var b = new Endpoint();
    await a.Initialize("spawn_a@localhost");
    await b.Initialize("spawn_b@localhost");
    await a.Connect(b, visible);
    await b.Connect(a, visible);
    var reports = await Observe(a.Runtime);
    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var worker = b.Runtime.Spawn(async ctx =>
    {
        ctx.Dictionary[Term.A("$process_label")] = Term.A("remote_worker");
        ready.SetResult();
        return await ctx.ReceiveAsync<Term>(_ => null) ?? Nil.Value;
    });
    await ready.Task.WaitAsync(deadline);
    var target = new Pid(b.Runtime.Node, worker.Pid.Id, worker.Pid.Creation);
    var root = a.Runtime.Spawn(async c =>
    {
        var nodes = await a.Runtime.Modules.Call(c, "erlang", "nodes");
        if (Cons.Items(nodes).Contains(Term.A(b.Runtime.Node)) != visible)
            throw new InvalidOperationException("Unexpected node visibility");
        await a.Runtime.Modules.Call(c, "erlang", "link", target);
        return await Crash(c);
    });
    var forward = a.Pump(b, worker.Completion);
    var reverse = b.Pump(a, worker.Completion);
    var reason = await root.Completion.WaitAsync(deadline);
    if (!reason.Equals(Term.A("boom")) || !(await worker.Completion.WaitAsync(deadline)).Equals(reason))
        throw new InvalidOperationException(reason.ToString());
    await Task.WhenAll(forward, reverse).WaitAsync(deadline);
    var entries = Cons.Items(reports.Single()).ToArray();
    if (entries.Length != (visible ? 1 : 0) || visible &&
        (!Field(entries[0], "pid").Equals(target)
        || !Field(entries[0], "process_label").Equals(Term.A("remote_worker"))
        || !Field(entries[0], "trap_exit").Equals(Term.A("false"))))
        throw new InvalidDataException(reports.Single().ToString());
    Console.WriteLine($"remote {visible.ToString().ToLowerInvariant()} {entries.Length}");
}

await using (var runtime = new ProcessRuntime(2))
{
    OtpModules.Register(runtime.Modules);
    var reports = await Observe(runtime, true);
    var parent = runtime.Spawn(async c => await c.ReceiveAsync<Term>(_ => null) ?? Nil.Value);
    var child = runtime.Spawn(c => runtime.Modules.Call(c, "proc_lib", "init_p",
        parent.Pid, Nil.Value, Term.A("proc_lib"), Term.A("wake_up"),
        Term.List(Term.A("erlang"), Term.A("exit"), Term.List(Term.A("boom")))));
    if (!(await child.Completion.WaitAsync(deadline)).Equals(Term.A("boom")) || reports.Count != 2)
        throw new InvalidOperationException("Expected two reports for the same exit");
    foreach (var report in reports)
    {
        Term Value(string name) => Cons.Items(report).Cast<TupleTerm>()
            .Single(pair => pair.Items[0].Equals(Term.A(name))).Items[1];
        if (!Value("pid").Equals(child.Pid) || !Value("ancestors").Equals(Term.List(parent.Pid))
            || Value("error_info") is not TupleTerm { Items: [Atom { Name: "exit" }, Atom { Name: "boom" }, var stack] })
            throw new InvalidDataException(report.ToString());
        Console.WriteLine($"{Value("initial_call")} {stack} {Value("stack_size")} {Value("reductions")}");
    }
}

// Reuse the test runner's internal pair of distribution controllers without
// widening the runtime API. Only the test adapter uses reflection.
sealed class Endpoint : IAsyncDisposable
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly Type Fixture = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "Erlang.Tests.dll"))
        .GetType("Erlang.Tests.ConnectedSpawnHostEndpoint", true)!;
    private readonly IAsyncDisposable endpoint = (IAsyncDisposable)Activator.CreateInstance(Fixture, true)!;
    public ProcessRuntime Runtime => (ProcessRuntime)Fixture.GetProperty("Runtime", Flags)!.GetValue(endpoint)!;
    private Task Invoke(string name, params object[] args) =>
        (Task)Fixture.GetMethod(name, Flags)!.Invoke(endpoint, args)!;

    public Task Initialize(string name)
    {
        OtpModules.Register(Runtime.Modules);
        return Invoke("Initialize", name);
    }

    public Task Connect(Endpoint remote, bool visible)
    {
        const ulong published = 1;
        ulong defaults = (ulong)Fixture.GetMethod("Connect", Flags)!.GetParameters()[1].DefaultValue!;
        return Invoke("Connect", remote.endpoint, visible ? defaults | published : defaults & ~published);
    }

    public async Task Pump(Endpoint remote, Task finished)
    {
        while (!finished.IsCompleted)
        {
            var read = (Task<byte[]>)Invoke("TakePacket");
            if (await Task.WhenAny(read, finished) == finished)
            {
                _ = read.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                return;
            }
            await remote.Invoke("PutPacket", await read);
        }
    }

    public ValueTask DisposeAsync() => endpoint.DisposeAsync();
}
