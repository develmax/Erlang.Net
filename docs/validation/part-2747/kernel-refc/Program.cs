using Erlang;
using static Erlang.Term;

string mode = args[0], work = Path.GetFullPath(args[1]);
bool strict = mode == "strict";
bool original = mode == "original";
bool originalGen = mode is "hybrid" or "original";
bool processMemory = args.Length == 3 && args[2] == "--process-memory";
const string module = "kernel_refc", key = "scheduler_wall_time";
const int clientCount = 12;
var timeout = TimeSpan.FromSeconds(30);
void Require(bool ok, string label)
{
    if (!ok)
        throw new InvalidOperationException($"{mode} {label}");
}
Require(mode is "strict" or "suite" or "hybrid" or "original", "mode");
if (strict)
{
    Require(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "embedded resources");
    Require(!Directory.EnumerateFiles(AppContext.BaseDirectory, "*.beam", SearchOption.AllDirectories).Any(), "BEAM file");
    Require(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll")), "BEAM engine");
}
var reference = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(work, "oracle.etf")));
var exports = Cons.Items(reference.Items[0]).ToArray();
var callbacks = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
var live = Cons.Items(reference.Items[2]).Cast<TupleTerm>().ToArray();
Require(exports.Length == 8 && callbacks.Length == 40 && live.Length == 19, "oracle shape");
RuntimeModuleSelection Choice(string name, string[] imports)
    => originalGen ? RuntimeModuleSelection.BeamWithRegistryImports(name, File.ReadAllBytes(Path.Combine(work, name + ".beam")), imports)
        : RuntimeModuleSelection.Managed(name);
string[] deps = ["erts_internal", "gen_server", "maps"];
List<RuntimeModuleSelection> modules = [
    RuntimeModuleSelection.Managed("erts_internal"),
    RuntimeModuleSelection.Managed("gen_server"),
    RuntimeModuleSelection.Managed("maps"),
    RuntimeModuleSelection.Managed("lists"),
    RuntimeModuleSelection.Managed("sys"),
    Choice("gen", ["lists", "maps", "proc_lib", "sys"]),
    Choice("proc_lib", ["lists", "maps", "sys"]),
    original ? RuntimeModuleSelection.Beam(module, File.ReadAllBytes(Path.Combine(work, module + ".beam")), deps)
        : RuntimeModuleSelection.Managed(module, deps)
];
if (!strict)
{
    modules.Add(RuntimeModuleSelection.Managed("timer"));
    modules.Add(RuntimeModuleSelection.BeamWithRegistryImports("kernel_SUITE",
        File.ReadAllBytes(Path.Combine(work, "kernel_SUITE.beam")), ["lists", "timer"]));
}
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection(modules), new RuntimeLibraryStartupOptions { ManagedOnly = strict }, CancellationToken.None);
var snapshot = vm.LibrarySelection.Modules;
Require(snapshot.Count == modules.Count && snapshot.All(row =>
    modules.Single(choice => choice.Module == row.Module).Backend == row.Backend
    && (row.Backend == RuntimeModuleBackend.Beam ? row.InputSha256 is not null
        : row.InputSha256 is null && row.ManagedAssemblies.Count != 0)), "backend identities");
var selected = snapshot.Single(row => row.Module == module);
Require(selected.Exports.Where(entry => entry.Name != "module_info")
    .Select(entry => (Term)Tuple(A(entry.Name), I(entry.Arity))).ToHashSet().SetEquals(exports), "exports");
Console.Error.WriteLine(string.Join(" ", snapshot.Select(row => $"{row.Module}:{row.Backend}")));
Exception? fault = null;
var worker = vm.Spawn(async context =>
{
    try
    {
        ValueTask<Term> Run(string m, string f, params Term[] argv) => vm.Modules.Call(context, m, f, argv);
        var started = (TupleTerm)await Run(module, "start_link");
        var server = (Pid)started.Items[1];
        Require(started.Equals(Tuple(A("ok"), server)), "startup");
        if (!strict)
        {
            try
            {
                Require((await Run("kernel_SUITE", "refc", Nil.Value)).Equals(A("ok")), "kernel_SUITE:refc/1");
            }
            catch (ErlangException error)
            {
                Console.Error.WriteLine($"kernel_SUITE:refc/1 {error.ExceptionClass}:{error.Reason} {error.StackTraceTerm}");
                Console.Error.WriteLine("state " + await Run("sys", "get_state", A(module)));
                Console.Error.WriteLine("monitors " + await Run("erlang", "process_info", server, A("monitors")));
                Console.Error.WriteLine("wall time " + await Run("erlang", "statistics", A(key)));
                throw;
            }
        }
        var aliases = new Dictionary<ReferenceTerm, int>();
        var element = vm.Functions.External(vm, new ExternalFunctionIdentity(A("erlang"), A("element"), 2));
        Term ConvertTerm(Term term, bool input)
        {
            Term ConvertChild(Term value) => ConvertTerm(value, input);
            switch (term)
            {
                case Atom { Name: "$self" } when input: return context.Self;
                case Atom { Name: "$server" } when input: return server;
                case Atom { Name: "$element" } when input: return element;
                case Pid pid:
                    Require(pid.Equals(context.Self) || pid.Equals(server), "unexpected pid");
                    return A(pid.Equals(context.Self) ? "$self" : "$server");
                case ReferenceTerm r:
                    if (!aliases.ContainsKey(r))
                        aliases.Add(r, aliases.Count + 1);
                    return Tuple(A("$ref"), I(aliases[r]));
                case FunctionTerm { LocalIdentity: { } local } fun:
                    return Tuple(A("$local"), local.Module, local.Name!, I(fun.Arity), I(local.Index),
                        I(local.OldUnique), local.Unique, ConvertChild(Cons.From(fun.Environment)));
                case FunctionTerm fun:
                    Require(fun.ExternalIdentity == element.ExternalIdentity, "unexpected function");
                    return A("$element");
                case TupleTerm tuple: return Tuple(tuple.Items.Select(ConvertChild).ToArray());
                case MapTerm map: return new MapTerm(map.Entries.Select(pair =>
                    new KeyValuePair<Term, Term>(ConvertChild(pair.Key), ConvertChild(pair.Value))));
                case Cons cell: return new Cons(ConvertChild(cell.Head), ConvertChild(cell.Tail));
                default: return term;
            }
        }

        async Task Compare(TupleTerm[] rows, string section)
        {
            aliases.Clear();
            int index = 0;
            foreach (var row in rows)
            {
                index++;
                var call = (TupleTerm)ConvertTerm(row.Items[0], true);
                string m = ((Atom)call.Items[0]).Name, f = ((Atom)call.Items[1]).Name;
                Term actual;
                try
                {
                    actual = Tuple(A("return"), await Run(m, f, Cons.Items(call.Items[2]).ToArray()));
                }
                catch (ErlangException error)
                {
                    actual = Tuple(A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                }
                actual = ConvertTerm(actual, false);
                if (!row.Items[1].Equals(actual))
                    throw new InvalidOperationException($"{mode} {section} {index} {call} expected {row.Items[1]}, actual {actual}");
            }
        }
        await Compare(live, "live");

        async Task<MapTerm> Counts()
        {
            var state = (MapTerm)await Run("sys", "get_state", A(module));
            Require(state.Entries.Count == 1, "state keys");
            return (MapTerm)state.Get(A(key));
        }
        async Task<Term> Info(string item)
        {
            var value = (TupleTerm)await Run("erlang", "process_info", server, A(item));
            Require(value.Items[0].Equals(A(item)), item);
            return value.Items[1];
        }
        async Task<Term> Memory()
        {
            Require((await Run("erlang", "garbage_collect", server)).Equals(A("true")), "server GC");
            var heap = (Integer)await Info("heap_size");
            var total = (Integer)await Info("total_heap_size");
            var stack = (Integer)await Info("stack_size");
            Require(heap.Value > 0 && total.Value >= heap.Value && stack.Value >= 0, "heap and stack");
            Require(await Info("garbage_collection_info") is Cons, "GC information");
            Term memory = A("unmeasured");
            if (processMemory)
            {
                memory = await Info("memory");
                Require(memory is Integer size && size.Value > 0, "memory");
            }
            return Tuple(heap, total, stack, memory);
        }
        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = Enumerable.Range(0, clientCount)
            .Select(_ => new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        var clients = ready.Select(completion => vm.Spawn(async client =>
        {
            try
            {
                ValueTask<Term> Enable() => vm.Modules.Call(client, "erlang", "system_flag", A(key), A("true"));
                Term first = await Enable();
                Require((await Enable()).Equals(A("true")), "second acquire");
                completion.SetResult(first);
                await release.Task.WaitAsync(client.Cancellation);
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
                throw;
            }
            return Nil.Value;
        })).ToArray();
        Term liveBytes;
        try
        {
            Term[] results = await Task.WhenAll(ready.Select(ready => ready.Task)).WaitAsync(timeout);
            Require(results.Count(result => result.Equals(A("false"))) == 1
                && results.Count(result => result.Equals(A("true"))) == clientCount - 1, "first acquire");
            var counts = await Counts();
            Require(counts.Entries.Count == clientCount, "client count");
            var refs = new HashSet<Term>();
            foreach (var client in clients)
            {
                var pair = (TupleTerm)counts.Get(client.Pid);
                Require(pair.Items.Count == 2 && pair.Items[0].Equals(I(2))
                    && pair.Items[1] is ReferenceTerm && refs.Add(pair.Items[1]), "client monitor");
            }
            var monitors = Cons.Items(await Info("monitors")).ToArray();
            Require(monitors.Length == clientCount && monitors.ToHashSet().SetEquals(
                clients.Select(client => (Term)Tuple(A("process"), client.Pid))), "live monitors");
            liveBytes = await Memory();
            Require(counts.Equals(await Counts()), "state after server GC");
        }
        finally
        {
            release.TrySetResult();
        }
        var exits = await Task.WhenAll(clients.Select(client => client.Completion)).WaitAsync(timeout);
        Require(exits.All(reason => reason.Equals(A("normal"))), "clients exited");
        using (var drain = new CancellationTokenSource(timeout))
        {
            while ((await Counts()).Entries.Count != 0)
                await Task.Delay(10, drain.Token);
        }
        Require(await Info("monitors") is Nil, "monitors drained");
        Require((await Run("erlang", "statistics", A(key))).Equals(A("undefined")), "wall time disabled");
        Term drained = await Memory();
        long allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        Require(allocatedBytes > 0, "CLR allocation sample");
        Console.WriteLine($"heap_total_stack_memory live={liveBytes} drained={drained} clr_allocated_bytes={allocatedBytes}");
        Require((await Run("gen_server", "stop", A(module))).Equals(A("ok")), "shutdown");
        Require((await Run("erlang", "whereis", A(module))).Equals(A("undefined")), "unregistered");
        await Compare(callbacks, "callbacks");
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass}:{guest.Reason} {guest.StackTraceTerm}");
        fault = error;
    }
    return Nil.Value;
});
var reason = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(100));
if (fault is not null)
    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(fault).Throw();
Require(reason.Equals(A("normal")), $"exit {reason}");
if (strict)
{
    vm.AssertManagedOnly();
    Require(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Erlang.Runtime.Beam"), "engine loaded");
}
Console.WriteLine($"ok {mode} exports={exports.Length} callbacks={callbacks.Length} live={live.Length} clients={clientCount}"
    + (strict ? "" : " kernel_SUITE:refc/1=ok"));
