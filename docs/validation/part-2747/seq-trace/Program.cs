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

Check(mode is "strict" or "suite" or "original", "mode");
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
var callSet = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data, "calls.etf")));
var exports = Cons.Items(callSet.Items[0]).Cast<TupleTerm>().Select(entry =>
    (((Atom)entry.Items[0]).Name, (int)((Integer)entry.Items[1]).Value)).ToHashSet();
var calls = Cons.Items(callSet.Items[1]).Cast<TupleTerm>().ToArray();
Check(exports.Count == 9 && calls.Length == 218, "OTP export and call count");
RuntimeModuleSelection Original(string name, params string[] dependencies)
    => RuntimeModuleSelection.BeamWithRegistryImports(name, File.ReadAllBytes(Path.Combine(data, name + ".beam")), dependencies);
List<RuntimeModuleSelection> modules = [mode == "original" ? Original("seq_trace") : RuntimeModuleSelection.Managed("seq_trace")];
if (strict)
    modules.Add(RuntimeModuleSelection.Managed("erlang"));
else
{
    modules.Add(RuntimeModuleSelection.Managed("lists"));
    modules.Add(RuntimeModuleSelection.Managed("erpc"));
    modules.Add(RuntimeModuleSelection.Managed("rpc"));
    modules.Add(RuntimeModuleSelection.Managed("proplists"));
    modules.Add(RuntimeModuleSelection.Managed("ets"));
    modules.Add(RuntimeModuleSelection.Managed("maps"));
    modules.Add(RuntimeModuleSelection.Managed("binary"));
    modules.Add(Original("calendar", "lists", "proplists"));
    modules.Add(Original("ct", "ct_logs", "ct_util", "io", "io_lib", "lists", "os"));
    modules.Add(Original("ct_logs", "calendar", "ct_util", "io", "io_lib", "lists", "os", "proplists"));
    modules.Add(Original("ct_util", "calendar", "ct_logs", "ets", "io", "io_lib", "lists", "proplists"));
    modules.Add(Original("io", "io_lib", "net_kernel"));
    modules.Add(Original("io_lib", "io", "io_lib_format", "io_lib_pretty", "lists", "maps"));
    modules.Add(Original("io_lib_format", "binary", "io_lib", "io_lib_pretty", "lists"));
    modules.Add(Original("io_lib_pretty", "binary", "io", "io_lib", "lists", "maps"));
    modules.Add(Original("net_kernel", "binary", "ets", "io", "io_lib", "lists", "maps", "os"));
    modules.Add(Original("os", "binary", "lists"));
    modules.Add(Original("seq_trace_SUITE", "ct", "ets", "io", "lists", "os", "proplists", "rpc", "seq_trace"));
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
var seq = actualModules.Single(row => row.Module == "seq_trace");
var published = seq.Exports.Where(x => x.Name != "module_info").Select(x => (x.Name,x.Arity)).ToHashSet();
Check(published.SetEquals(exports), "OTP export names");
if (mode != "original")
    Check(seq.ManagedAssemblies.Any(x => x.ModuleVersionId == typeof(SeqTraceModule).Module.ModuleVersionId), "assembly source");

// Accept only the diagnostics produced by the original suite and CT outside a running CT server.
var diagnostics = new Queue<Term>();
foreach (var (timestamp, flags) in new[] { ("timestamp", 15), ("monotonic_timestamp", 39), ("strict_monotonic_timestamp", 23) })
{
    Term values = List(A(timestamp), I(flags));
    diagnostics.Enqueue(values);
    diagnostics.Enqueue(Nil.Value);
    diagnostics.Enqueue(values);
}
int exits = 0;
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
        Check(argvList.Length == 2, format);
        if (format == "~p~n")
        {
            Console.Error.WriteLine(Cons.Items(argvList[1]).Single());
            exits++;
        }
        else
        {
            Check(format.Contains("Type ~p, flags = ~p~n", StringComparison.Ordinal)
                || format == "Warning: ct_logs not started~n", format);
            Same(diagnostics.Dequeue(), argvList[1], format);
            Console.Error.WriteLine($"{format} {argvList[1]}");
        }
        vm.Send(from, Tuple(A("io_reply"), tag, A("ok")));
    }
});

if (device is not null) vm.Register("user", device.Pid);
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

await InActor("seq_trace", async context =>
{
    Term Bind(Term input) => input switch
    {
        Atom { Name: "seq_probe_self" } => context.Self,
        TupleTerm tuple => Tuple(tuple.Items.Select(Bind).ToArray()),
        Cons c => new Cons(Bind(c.Head), Bind(c.Tail)),
        _ => input
    };
    int failed = 0;
    for (int i = 0; i < calls.Length; i++)
    {
        var row = (TupleTerm)Bind(calls[i]);
        string function = ((Atom)row.Items[0]).Name;
        Term[] arguments = Cons.Items(row.Items[1]).ToArray();
        Term result;
        try
        {
            result = Tuple(A("return"), await vm.Modules.Call(context, "seq_trace", function, arguments));
        }
        catch (ErlangException error)
        {
            result = Tuple(A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
        }
        Term token = await vm.Modules.Call(context, "seq_trace", "get_token");
        Term tracer = await vm.Modules.Call(context, "seq_trace", "get_system_tracer");
        Term actual = Tuple(A(function), row.Items[1], result, token, tracer);
        if (!row.Equals(actual))
        {
            Console.Error.WriteLine($"#{i} expected {row}, got {actual}");
            failed++;
        }
    }
    Check(failed == 0, $"different call/outcome/state rows {failed}");
});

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
    foreach (string test in new[] { "token_set_get", "print", "send", "trace_exit", "old_heap_token", "mature_heap_token" })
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
    Check(diagnostics.Count == 0 && exits == 4, "incomplete diagnostic handling");
}
else
    vm.AssertManagedOnly();
Console.WriteLine($"ok {mode} calls={calls.Length} reset={rows.Length} queues={queues.Length}" +
    (strict ? "" : " barriers=12 seq_trace_SUITE=token_set_get,print,send,recv,trace_exit,old_heap_token,mature_heap_token"));
