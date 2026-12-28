using Erlang;
using static Erlang.Term;

internal static class ExtraStatistics
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public static async Task Run(string lane, string data, string profile, bool strict, bool service)
    {
        string module = profile == "reductions" ? "reduction_protocol" : "io_trace_protocol";
        if (strict)
        {
            Require(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
                .Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)));
            foreach (string path in new[] { data, AppContext.BaseDirectory })
                Require(!Directory.EnumerateFiles(path, "*.beam", SearchOption.AllDirectories).Any());
            Require(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll")));
        }
        var choices = new List<RuntimeModuleSelection>
        {
            strict ? RuntimeModuleSelection.Managed("erlang")
                : RuntimeModuleSelection.BeamWithRegistryImports(module, File.ReadAllBytes(Path.Combine(data, module + ".beam")), [])
        };
        if (service)
        {
            foreach (var dependency in new[] { "erts_internal", "gen_server", "maps", "lists", "sys", "gen", "proc_lib" })
                choices.Add(RuntimeModuleSelection.Managed(dependency));
            choices.Add(RuntimeModuleSelection.Managed("kernel_refc", ["erts_internal", "gen_server", "maps"]));
        }
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(choices),
            new RuntimeLibraryStartupOptions(bootstrapFileSystem: profile == "io-trace") { ManagedOnly = strict },
            CancellationToken.None
        );
        Require(runtime.LibrarySelection.Modules.Count == choices.Count && runtime.LibrarySelection.Modules.All(m =>
            choices.Single(c => c.Module == m.Module).Backend == m.Backend &&
            (m.Backend == RuntimeModuleBackend.Beam ? m.InputSha256 is not null
                : m.InputSha256 is null && m.ManagedAssemblies.Count > 0)));
        Term value = profile == "reductions"
            ? await MeasureReductions(runtime, strict)
            : await ObserveIo(runtime, strict, service);
        if (strict)
        {
            runtime.AssertManagedOnly();
            Require(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Erlang.Runtime.Beam"));
        }
        string label = $"{lane}-{profile}-{runtime.ActorDispatchCapacity}";
        File.WriteAllBytes(Path.Combine(data, label + ".etf"), ExternalTermFormat.Encode(value));
        Console.WriteLine($"ok {label}");
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Invalid intrinsic, source or actor result");
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!actual.Equals(expected)) throw new InvalidOperationException($"{actual} != {expected}");
    }

    private static ValueTask<Term> Bif(ProcessContext c, string function, params Term[] args)
        => c.Runtime.Modules.Call(c, "erlang", function, args);

    private static async Task<Term> MeasureReductions(ProcessRuntime vm, bool strict)
    {
        Require(vm.ActorDispatchCapacity == 1);
        var data = new List<Term>();
        for (int i = 0; i < 32; i++)
        {
            var worker = vm.Spawn(async context =>
            {
                try
                {
                    if (!strict)
                    {
                        data.Add(await vm.Modules.Call(context, "reduction_protocol", "run"));
                        return Nil.Value;
                    }
                    ValueTask<Term> Read(string key) => Bif(context, "statistics", A(key));
                    async Task<Term> Self() => ((TupleTerm)await Bif(context, "process_info", context.Self, A("reductions"))).Items[1];
                    Term r0 = ((TupleTerm)await Read("reductions")).Items[0];
                    Term e0 = ((TupleTerm)await Read("exact_reductions")).Items[0];
                    Term p0 = await Self();
                    Equal(await Bif(context, "bump_reductions", I(37)), A("true"));
                    Term p1 = await Self();
                    var r1 = await Read("reductions");
                    var e1 = await Read("exact_reductions");
                    Equal(await Bif(context, "yield"), A("true"));
                    Term p2 = await Self();
                    var r2 = await Read("reductions");
                    var e2 = await Read("exact_reductions");
                    data.Add(Tuple(Tuple(r0, e0), Tuple(p0, p1, p2), r1, e1, r2, e2));
                }
                catch (ErlangException guest)
                {
                    Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
                    throw;
                }
                return Nil.Value;
            });
            Equal(await worker.Completion.WaitAsync(Timeout), A("normal"));
        }
        return Cons.From(data);
    }

    private static async Task<Term> ObserveIo(ProcessRuntime vm, bool strict, bool service)
    {
        var measured = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var root = vm.Spawn(async controller =>
        {
            if (service)
            {
                var started = await vm.Modules.Call(controller, "kernel_refc", "start_link");
                Require(started is TupleTerm { Items: [Atom { Name: "ok" }, Pid] });
            }
            var child = vm.Spawn(async context =>
            {
                try
                {
                    Term observation = strict
                        ? await ManagedIo(context, controller.Self)
                        : await vm.Modules.Call(context, "io_trace_protocol", "run", controller.Self);
                    measured.TrySetResult(observation);
                    await stop.Task.WaitAsync(Timeout);
                }
                catch (Exception error)
                {
                    if (error is ErlangException guest)
                        Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
                    measured.TrySetException(error);
                }
                return Nil.Value;
            });
            try
            {
                var observations = await measured.Task.WaitAsync(Timeout);
                var barrier = await Bif(controller, "trace_delivered", child.Pid);
                var events = new List<Term>();
                while (true)
                {
                    var message = (TupleTerm)(await controller.ReceiveAsync<Term>(m => m, Timeout) ?? throw new TimeoutException());
                    if (message.Equals(Tuple(A("trace_delivered"), child.Pid, barrier))) break;
                    Equal(message, Tuple(A("trace"), child.Pid, A("receive"), message.Items[3]));
                    events.Add(message.Items[3]);
                }
                result.TrySetResult(Tuple(I(vm.ActorDispatchCapacity), observations, Cons.From(events)));
            }
            catch (Exception failure)
            {
                result.TrySetException(failure);
            }
            finally
            {
                stop.TrySetResult();
                Equal(await child.Completion.WaitAsync(Timeout), A("normal"));
                if (service)
                {
                    Equal(await vm.Modules.Call(controller, "gen_server", "stop", A("kernel_refc")), A("ok"));
                    Equal(await Bif(controller, "whereis", A("kernel_refc")), A("undefined"));
                }
            }
            return Nil.Value;
        });
        Equal(await root.Completion.WaitAsync(Timeout + Timeout), A("normal"));
        return await result.Task.WaitAsync(Timeout);
    }

    private static async Task<Term> ManagedIo(ProcessContext context, Pid observer)
    {
        ValueTask<Term> Call(string function, params Term[] args) => Bif(context, function, args);
        async ValueTask<Term> Sample()
        {
            Equal(await Call("trace", context.Self, A("true"), List(A("receive"), Tuple(A("tracer"), observer))), I(1));
            var stats = await Call("statistics", A("io"));
            Equal(await Call("trace", context.Self, A("false"), List(A("receive"))), I(1));
            return stats;
        }
        await Call("process_flag", A("scheduler"), I(1));
        var firstLane = await Call("system_info", A("scheduler_id"));
        var initial = await Sample();
        var port = await Call("open_port", Tuple(A("spawn"), A("ram_file_drv")), List(A("binary")));
        async Task<Term> Command(byte[] bytes)
        {
            Equal(await Call("port_command", port, new BitString(bytes)), A("true"));
            var response = (TupleTerm)(await context.ReceiveAsync<Term>(m => m, Timeout) ?? throw new TimeoutException());
            Term data = ((TupleTerm)response.Items[1]).Items[1];
            Equal(response, Tuple(port, Tuple(A("data"), data)));
            return data;
        }
        var opened = await Command([1, 0, 0, 0, 3, 42, 36, 98]);
        var afterOpen = await Sample();
        await Call("process_flag", A("scheduler"), I(context.Runtime.ActorDispatchCapacity));
        var lastLane = await Call("system_info", A("scheduler_id"));
        var read = await Command([2, 0, 0, 0, 3]);
        var afterRead = await Sample();
        Equal(await Call("port_close", port), A("true"));
        var closed = await Sample();
        var check = await Call("process_info", context.Self, List(A("status"), A("message_queue_len"), A("messages")));
        return Tuple(firstLane, lastLane, opened, read, initial, afterOpen, afterRead, closed, check);
    }
}
