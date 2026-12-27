using Erlang;
using static Erlang.Term;

string mode = args[0], data = Path.GetFullPath(args[1]);
bool strict = mode == "strict";
var timeout = TimeSpan.FromSeconds(50);
void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException($"{mode}: {label}");
}
void Same(Term expected, Term actual, string label)
{
    Check(expected.Equals(actual), $"{label} expected {expected}, got {actual}");
}

Check(mode is "strict" or "suite", "mode");
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] { data, AppContext.BaseDirectory })
        Check(!Directory.EnumerateFiles(path, "*.beam", SearchOption.AllDirectories).Any(), "BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll")), "BEAM engine");
}
var reference = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data, "oracle.etf")));
var rows = Cons.Items(reference.Items[0]).Cast<TupleTerm>().ToArray();
var queues = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
Check(rows.Length == 11 && queues.Length == 2, "oracle shape");
RuntimeModuleSelection Original(string name, params string[] dependencies)
    => RuntimeModuleSelection.BeamWithRegistryImports(name, File.ReadAllBytes(Path.Combine(data, name + ".beam")), dependencies);
List<RuntimeModuleSelection> modules = [];
if (strict)
    modules.Add(RuntimeModuleSelection.Managed("erlang"));
else
{
    modules.Add(RuntimeModuleSelection.Managed("lists"));
    modules.Add(RuntimeModuleSelection.Managed("erpc"));
    modules.Add(RuntimeModuleSelection.Managed("rpc"));
    modules.Add(Original("io", "net_kernel"));
    modules.Add(Original("net_kernel", "io", "lists", "rpc", "erpc"));
    modules.Add(Original("seq_trace"));
    modules.Add(Original("seq_trace_SUITE", "seq_trace", "io", "lists", "rpc"));
    modules.Add(Original("reset_protocol", "seq_trace", "seq_trace_SUITE"));
}
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection(modules), new RuntimeLibraryStartupOptions { ManagedOnly = strict }, CancellationToken.None);
var actualModules = vm.LibrarySelection.Modules;
Check(actualModules.Count == modules.Count && actualModules.All(row =>
    modules.Single(m => m.Module == row.Module).Backend == row.Backend
    && (row.Backend == RuntimeModuleBackend.Beam ? row.InputSha256 is not null
        : row.InputSha256 is null && row.ManagedAssemblies.Count != 0)), "selection");
Console.Error.WriteLine(string.Join(" ", actualModules.Select(row => $"{row.Module}:{row.Backend}")));

// The suite emits one-term ~p diagnostics through its normal OTP I/O protocol.
ProcessHandle? device = strict ? null : vm.Spawn(async context =>
{
    while (true)
    {
        Term? request = await context.ReceiveAsync<Term>(value => value, timeout);
        if (request is Atom { Name: "stop" }) return Nil.Value;
        if (request is not TupleTerm { Items: [Atom { Name: "io_request" }, Pid from, var tag,
            TupleTerm { Items: [Atom { Name: "put_chars" }, Atom { Name: "unicode" }, Atom { Name: "io_lib" },
                Atom { Name: "format" }, var argv] }] })
            throw new InvalidOperationException($"unexpected I/O request {request}");
        Term[] argvList = Cons.Items(argv).ToArray();
        string format = Text(argvList[0]);
        Check(argvList.Length == 2 && format == "~p~n", format);
        Console.Error.WriteLine(Cons.Items(argvList[1]).Single());
        vm.Send(from, Tuple(A("io_reply"), tag, A("ok")));
    }
});

async Task InActor(string label, Func<ProcessContext, Task> test)
{
    Exception? failure = null;
    var actor = vm.Spawn(async context =>
    {
        try
        {
            if (device is not null) Check(vm.SetGroupLeader(device.Pid, context.Self), "group leader");
            await test(context);
        }
        catch (Exception error)
        {
            if (error is ErlangException guest)
                Console.Error.WriteLine($"{label}: {guest.ExceptionClass}:{guest.Reason} {guest.StackTraceTerm}");
            failure = error;
        }
        return Nil.Value;
    });
    Term reason = await actor.Completion.WaitAsync(timeout);
    if (failure is not null) throw new InvalidOperationException(label, failure);
    Same(A("normal"), reason, label);
    Console.Error.WriteLine($"{label} passed");
}

await InActor("BIFs", async context =>
{
    ValueTask<Term> Run(string f, params Term[] arguments) => vm.Modules.Call(context, "erlang", f, arguments);
    ValueTask<Term> Set(string key, Term value) => Run("seq_trace", A(key), value);
    ValueTask<Term> Reset(Term value) => Run("system_flag", A("reset_seq_trace"), value);
    async Task<Term> Fields() => Tuple(await Run("seq_trace_info", A("label")), await Run("seq_trace_info", A("serial")),
        await Run("seq_trace_info", A("print")));
    async Task<Term> Next()
    {
        Term message = await context.ReceiveAsync<Term>(term => term, timeout) ?? throw new TimeoutException();
        return Tuple(message, await Fields());
    }
    var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var tracer = vm.Spawn(async _ => { await stop.Task.WaitAsync(timeout); return Nil.Value; });
    Term yes = A("true");
    try
    {
        Same(yes, await Reset(yes), "initial reset");
        Same(A("false"), await Run("system_flag", A("sequential_tracer"), tracer.Pid), "set tracer");
        foreach (var row in rows)
        {
            Term input = row.Items[0];
            await Set("label", Tuple(A("before"), input));
            await Set("serial", Tuple(I(5), I(7)));
            await Set("print", yes);
            Term before = await Fields();
            Term reset = await Reset(input);
            Term after = await Fields();
            Term old = await Set("label", I(19));
            var token = (TupleTerm)await Set("sequential_trace_token", Nil.Value);
            Check(token.Items.Count == 5 && token.Items[3].Equals(context.Self), "source PID");
            Term compact = Tuple(token.Items[0], token.Items[1], token.Items[2], token.Items[4]);
            Same(Tuple(A("sequential_tracer"), tracer.Pid), await Run("system_info", A("sequential_tracer")), "tracer retained");
            Same(row, Tuple(input, before, reset, after, old, compact, yes), "ignored selector value");
        }
        foreach (var queue in queues)
        {
            Term placement = queue.Items[0];
            await Run("process_flag", A("message_queue_data"), placement);
            Term options = List(A("priority"));
            Term alias = await Run("alias", options);
            await Set("label", Tuple(A("queued"), placement));
            await Set("serial", Tuple(I(5), I(7)));
            await Run("send", context.Self, Tuple(A("ordinary"), placement));
            Same(A("ok"), await Run("send", alias, Tuple(A("priority"), placement), options), "priority send");
            Same(yes, await Reset(yes), "queue reset");
            Same(yes, await Run("garbage_collect"), "collector");
            Term first = await Next();
            Term second = await Next();
            Same(yes, await Run("unalias", alias), "unalias");
            await Set("label", Tuple(A("fresh"), placement));
            await Run("send", context.Self, Tuple(A("after_reset"), placement));
            Term last = await Next();
            Same(yes, await Reset(yes), "end reset");
            Same(queue, Tuple(placement, first, second, last), "queue");
        }
    }
    finally
    {
        Term previous = await Run("system_flag", A("sequential_tracer"), A("false"));
        stop.TrySetResult();
        Same(tracer.Pid, previous, "restore tracer");
        Same(A("normal"), await tracer.Completion.WaitAsync(timeout), "tracer exit");
    }
});
if (!strict)
{
    await InActor("reset_protocol", async context =>
        Same(reference, await vm.Modules.Call(context, "reset_protocol", "run"), "original protocol"));
    foreach (string test in new[] { "print", "send", "trace_exit" })
    {
        await InActor(test, async context =>
        {
            Term expected = test == "print" ? Cons.From(Enumerable.Repeat<Term>(A("ok"), 8)) : A("ok");
            Same(expected, await vm.Modules.Call(context, "seq_trace_SUITE", test, Nil.Value), test);
        });
    }
    foreach (string ordering in new[] { "consumed", "pending", "split" })
        foreach (string stamp in new[] { "no_timestamp", "timestamp", "monotonic_timestamp", "strict_monotonic_timestamp" })
            await InActor(ordering + " " + stamp, async context =>
                Same(A("ok"), await vm.Modules.Call(context, "reset_protocol", "receive_barrier", A(ordering), A(stamp)), ordering));
    await InActor("recv", async context =>
    {
        try
        {
            Same(A("ok"), await vm.Modules.Call(context, "seq_trace_SUITE", "recv", Nil.Value), "recv");
        }
        catch (ErlangException)
        {
            Console.Error.WriteLine("post-failure tracer events " + await vm.Modules.Call(context, "seq_trace_SUITE", "stop_tracer", I(0)));
            throw;
        }
    });
    vm.Send(device!.Pid, A("stop"));
    Same(A("normal"), await device.Completion.WaitAsync(timeout), "device exit");
}
else
    vm.AssertManagedOnly();
Console.WriteLine($"ok {mode} reset={rows.Length} queues={queues.Length}" +
    (strict ? "" : " barriers=12 seq_trace_SUITE=print,send,recv,trace_exit"));
