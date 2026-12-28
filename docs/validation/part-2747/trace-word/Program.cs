using Erlang;
using static Erlang.Term;

string mode = args[0], data = Path.GetFullPath(args[1]);
bool strict = mode == "strict";
var timeout = TimeSpan.FromSeconds(45);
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
var direct = Cons.Items(reference.Items[0]).Cast<TupleTerm>().ToArray();
var scenarios = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
int count = scenarios.Sum(scenario => Cons.Items(scenario.Items[2]).Count());
Check(direct.Length == 80 && scenarios.Length == 4 && count == 15, "oracle shape");
RuntimeModuleSelection Original(string name, params string[] dependencies)
    => RuntimeModuleSelection.BeamWithRegistryImports(name, File.ReadAllBytes(Path.Combine(data, name + ".beam")), dependencies);
List<RuntimeModuleSelection> modules = [];
if (strict)
    modules.Add(RuntimeModuleSelection.Managed("erlang"));
else
{
    modules.Add(RuntimeModuleSelection.Managed("lists"));
    modules.Add(Original("io", "net_kernel"));
    modules.Add(Original("net_kernel", "ets", "io", "lists"));
    modules.Add(Original("ets", "io", "lists"));
    modules.Add(Original("trace_sessions", "ets", "io", "lists"));
    modules.Add(Original("match_spec_SUITE", "ets", "trace_sessions", "io", "lists"));
    modules.Add(Original("tcw_echo"));
}
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection(modules), new RuntimeLibraryStartupOptions { ManagedOnly = strict }, CancellationToken.None);
var actualModules = vm.LibrarySelection.Modules;
Check(actualModules.Count == modules.Count && actualModules.All(row =>
    modules.Single(m => m.Module == row.Module).Backend == row.Backend
    && (row.Backend == RuntimeModuleBackend.Beam ? row.InputSha256 is not null
        : row.InputSha256 is null && row.ManagedAssemblies.Count != 0)), "selection");
Console.Error.WriteLine(string.Join(" ", actualModules.Select(row => $"{row.Module}:{row.Backend}")));
if (strict)
    vm.Modules.Register("tcw_echo", "echo", 1, (_, arguments) => ValueTask.FromResult(arguments[0]));

// Group leader for the suite's diagnostic output. Emit each ~p argument using the host term printer.
int logged = 0;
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
        string[] parts = format.Replace("~n", "\n", StringComparison.Ordinal).Split("~p");
        Term[] values = Cons.Items(argvList[1]).ToArray();
        Check(argvList.Length == 2 && values.Length == parts.Length - 1 && parts[^1] == "\n", format);
        for (int i = 0; i < values.Length; i++)
            Console.Error.Write(parts[i] + values[i]);
        Console.Error.WriteLine();
        logged++;
        vm.Send(from, Tuple(A("io_reply"), tag, A("ok")));
    }
});
Exception? failure = null;
var controller = vm.Spawn(async context =>
{
    try
    {
        ValueTask<Term> Run(string f, params Term[] arguments) => vm.Modules.Call(context, "erlang", f, arguments);
        ValueTask<Term> Read() => Run("system_info", A("trace_control_word"));
        if (device is not null)
        {
            Check(vm.SetGroupLeader(device.Pid, context.Self), "group leader");
            Term table = A("trace_sessions");
            Same(table, await vm.Modules.Call(context, "ets", "new", table, List(A("public"), A("named_table"))), "ETS table");
            Same(A("ok"), await vm.Modules.Call(context, "match_spec_SUITE", "trace_control_word", Nil.Value), "suite result");
            Check(logged == 20, $"suite output contained {logged} messages");
        }
        int index = 0;
        foreach (TupleTerm row in direct)
        {
            index++;
            string function = ((Atom)row.Items[0]).Name;
            Term[] arguments = Cons.Items(row.Items[1]).ToArray();
            Term outcome;
            try
            {
                outcome = Tuple(A("return"), await Run(function, arguments));
            }
            catch (ErlangException error)
            {
                outcome = Tuple(A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
            }
            Same(row.Items[2], outcome, $"call {index} {function}{row.Items[1]}");
            Same(row.Items[3], await Read(), $"state after call {index}");
        }
        index = 0;
        foreach (TupleTerm scenario in scenarios)
        {
            index++;
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker = vm.Spawn(async tracee =>
            {
                await start.Task.WaitAsync(timeout);
                try
                {
                    foreach (Term input in Cons.Items(scenario.Items[1]))
                        Same(input, await vm.Modules.Call(tracee, "tcw_echo", "echo", input), "echo result");
                    done.SetResult();
                }
                catch (Exception exception)
                {
                    done.SetException(exception);
                }
                await finish.Task.WaitAsync(timeout);
                return Nil.Value;
            });
            try
            {
                Term mfa = Tuple(A("tcw_echo"), A("echo"), I(1));
                Same(I(1), await Run("trace_pattern", mfa, scenario.Items[0], List(A("global"))), "trace pattern");
                Same(I(1), await Run("trace", worker.Pid, A("true"), List(A("call"))), "trace");
                start.SetResult();
                await done.Task.WaitAsync(timeout);
                Term referenceId = await Run("trace_delivered", worker.Pid);
                Term barrier = Tuple(A("trace_delivered"), worker.Pid, referenceId);
                var actual = new List<Term>();
                while (true)
                {
                    Term? message = await context.ReceiveAsync<Term>(value => value, timeout);
                    if (barrier.Equals(message)) break;
                    if (message is not TupleTerm tuple || tuple.Items[0] is not Atom { Name: "trace" }
                        || !tuple.Items[1].Equals(worker.Pid))
                        throw new InvalidOperationException($"unexpected event {message}");
                    actual.Add(Tuple([A("trace"), A("$worker"), .. tuple.Items.Skip(2)]));
                }
                Same(scenario.Items[2], Cons.From(actual), $"pattern {index}");
                Same(scenario.Items[3], await Read(), $"state after pattern {index}");
                Same(I(1), await Run("trace_pattern", mfa, A("false"), List(A("global"))), "trace cleanup");
            }
            finally
            {
                start.TrySetResult();
                finish.TrySetResult();
            }
            Same(A("normal"), await worker.Completion.WaitAsync(timeout), "worker exit");
        }
        Same(I(0), await Read(), "final word");
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass}:{guest.Reason} {guest.StackTraceTerm}");
        failure = error;
    }
    return Nil.Value;
});
Term reason = await controller.Completion.WaitAsync(timeout);
if (device is not null)
{
    vm.Send(device.Pid, A("stop"));
    Same(A("normal"), await device.Completion.WaitAsync(timeout), "device exit");
}
if (failure is not null) throw new InvalidOperationException(mode, failure);
Same(A("normal"), reason, "controller exit");
if (strict) vm.AssertManagedOnly();
Console.WriteLine($"ok {mode} calls={direct.Length} patterns={scenarios.Length} messages={count}" +
    (strict ? "" : " match_spec_SUITE:trace_control_word/1=ok"));
