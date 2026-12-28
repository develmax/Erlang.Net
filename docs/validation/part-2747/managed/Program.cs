using Erlang;

static void Require(bool value, string operation)
{
    if (!value)
        throw new InvalidOperationException(operation);
}

Require(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
    .Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "Embedded OTP resource");
Require(!Directory.EnumerateFiles(AppContext.BaseDirectory, "*.beam", SearchOption.AllDirectories).Any(), "External BEAM file");
Require(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll")), "BEAM execution engine");
foreach (bool selected in new[] { false, true })
{
    await using ProcessRuntime vm = selected
        ? await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([
                RuntimeModuleSelection.Managed("erts_internal"),
                RuntimeModuleSelection.Managed("lists"),
                RuntimeModuleSelection.Managed("queue")
            ]),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        )
        : new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
    Require(vm.ManagedOnly && vm.LibrarySelection.Modules.Count == (selected ? 3 : 0)
        && vm.LibrarySelection.Modules.All(entry => entry.Backend == RuntimeModuleBackend.Managed
            && entry.ManagedAssemblies.Count > 0 && entry.InputSha256 is null), "Startup");
    Exception? fault = null;
    var worker = vm.Spawn(async context =>
    {
        try
        {
            ValueTask<Term> Call(string module, string function, params Term[] items) =>
                vm.Modules.Call(context, module, function, items);
            ValueTask<Term> Stats(string key) => Call("erlang", "statistics", Term.A(key));
            ValueTask<Term> Flag(string key, string state) => Call("erlang", "system_flag", Term.A(key), Term.A(state));
            ValueTask<Term> WallTime(string state) => selected
                ? Call("erts_internal", "scheduler_wall_time", Term.A(state))
                : Flag("scheduler_wall_time", state);
            var input = Term.List(Term.I(3), Term.I(1), Term.I(2));
            Term queue = await Call("queue", "from_list", input);
            Term restored = await Call("queue", "to_list", queue);
            Term sorted = await Call("lists", "sort", restored);
            Require(restored.Equals(input) && sorted.Equals(Term.List(Term.I(1), Term.I(2), Term.I(3))), "Queue / sort");
            Require((await Call("erts_internal", "cmp_term", Term.I(1), Term.I(2))).Equals(Term.I(-1)), "Comparison");
            if (selected)
            {
                Require((await Call("erts_internal", "cmp_term", Term.I(1), Term.I(2), Term.A("true"), Term.A("false")))
                    .Equals(Term.I(-1)), "Flagged comparison");
            }
            bool invalid = false;
            try
            {
                _ = await Call("queue", "from_list", Term.A("bad"));
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A("badarg")))
            {
                invalid = true;
            }
            Require(invalid, "Bad queue");
            Require((await Call("queue", "out", await Call("queue", "new")))
                .Equals(Term.Tuple(Term.A("empty"), Term.Tuple(Nil.Value, Nil.Value))), "Empty queue");
            vm.Send(context.Self, Term.A("marker"));
            var before = (TupleTerm)await Stats("garbage_collection");
            Require((await Call("erlang", "garbage_collect")).Equals(Term.A("true")), "Forced collection");
            var after = (TupleTerm)await Stats("garbage_collection");
            Require(((Integer)after.Items[0]).Value > ((Integer)before.Items[0]).Value
                && ((Integer)after.Items[1]).Value >= ((Integer)before.Items[1]).Value
                && after.Items[2].Equals(Term.I(0)), "GC result");
            Require((await Stats("scheduler_wall_time")).Equals(Term.A("undefined")), "Wall time before");
            if (selected)
            {
                // This isolated VM has no kernel_refc. A public call must expose that missing
                // service. The separate paired check below uses the native API in both engines.
                Require(!vm.Modules.IsModuleLoaded("kernel_refc"), "Unexpected kernel_refc");
                bool missing = false;
                try
                {
                    _ = await Flag("scheduler_wall_time", "true");
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.A("undef")))
                {
                    missing = true;
                }
                Require(missing, "Missing kernel_refc was hidden");
            }
            Require((await WallTime("true")).Equals(Term.A("false")), "Wall time enable");
            Require(await Stats("scheduler_wall_time") is Cons { Head: TupleTerm { Items.Count: 3 } }, "Wall time enabled");
            Require((await WallTime("false")).Equals(Term.A("true")), "Wall time disable");
            Require((await Stats("scheduler_wall_time")).Equals(Term.A("undefined")), "Wall time after");
            async Task Microstates()
            {
                Require(await Stats("microstate_accounting") is Cons { Head: MapTerm row }
                    && row.TryGet(Term.A("id"), out _)
                    && row.TryGet(Term.A("type"), out _)
                    && row.Get(Term.A("counters")) is MapTerm, "Microstates");
            }
            await Microstates();
            Require((await Flag("microstate_accounting", "true")).Equals(Term.A("false")), "Microstates enable");
            await Microstates();
            Require((await Flag("microstate_accounting", "false")).Equals(Term.A("true")), "Microstates disable");
            await Microstates();
            Require(context.Mailbox.Count == 1 &&
                Term.A("marker").Equals(await context.ReceiveAsync<Term>(message => message, TimeSpan.Zero)), "Mailbox");
        }
        catch (Exception error)
        {
            fault = error;
        }

        return Nil.Value;
    });
    var result = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(45));
    if (fault is not null)
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(fault).Throw();
    Require(result.Equals(Term.A("normal")), "Worker");
    vm.AssertManagedOnly();
    string path = selected ? "native" : "public";
    Console.WriteLine($"ok {path} queue sort compare badarg empty gc scheduler_wall_time microstate_accounting mailbox");
}
Require(!AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == "Erlang.Runtime.Beam"), "Loaded engine");
