using Erlang;
using static Erlang.Term;

string mode = args[0], data = Path.GetFullPath(args[1]);
bool strict = mode == "strict";
string profile = args[2];
if (mode is not ("strict" or "beam")) throw new ArgumentException(mode);
var reference = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data, profile + ".etf")));
var start = (TupleTerm)reference.Items[0];
var rows = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
int Count(int index) => (int)((Integer)start.Items[index]).Value;
int normal = Count(0), cpu = Count(2), io = Count(4);
void Check(bool value, string text)
{
    if (!value) throw new InvalidOperationException($"{mode} {profile}: {text}");
}
void Equal(Term expected, Term actual)
{
    Check(expected.Equals(actual), $"expected {expected}, got {actual}");
}
Check(rows.Length == 29 && Count(1) == normal && Count(3) == cpu, "oracle shape");
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] { data, AppContext.BaseDirectory })
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(), "BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")), "engine");
}
const string module = "scheduler_protocol";
const string dirty = "dirty_cpu_schedulers_online";
ProcessRuntimeOptions options = profile == "legacy"
    ? new ProcessRuntimeOptions { ManagedOnly = true }
    : new ProcessRuntimeOptions { ManagedOnly = true, DirtyCpuSchedulerCount = cpu, DirtyIoSchedulerCount = io };
await using var runtime = strict
    ? new ProcessRuntime("nonode@nohost",null,1<<20,null,normal,options)
    : await ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([RuntimeModuleSelection.BeamWithRegistryImports(
            module,File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]),
        new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = cpu, DirtyIoSchedulerCount = io }, CancellationToken.None);
if (!strict)
{
    var row = runtime.LibrarySelection.Modules.Single();
    Check(row.Module == module && row.Backend == RuntimeModuleBackend.Beam && row.InputSha256 is not null, "BEAM caller");
}
Exception? failure = null;
var actor = runtime.Spawn(async context =>
{
    ValueTask<Term> Set(Term key, Term value) => runtime.Modules.Call(context, strict ? "erlang" : module, strict ? "system_flag" : "set", key, value);
    ValueTask<Term> Info(string key) => runtime.Modules.Call(context, strict ? "erlang" : module, strict ? "system_info" : "info", A(key));
    ValueTask<Term> Stats(string key) => runtime.Modules.Call(context,"erlang","statistics",A(key));
    async Task<Term> State() => Tuple(await Info("schedulers"),await Info("schedulers_online"),await Info("dirty_cpu_schedulers"),
        await Info(dirty),await Info("dirty_io_schedulers"));
    async Task Settle(Term target)
    {
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!(await Info(dirty)).Equals(target)) await Task.Delay(1,timer.Token);
    }
    static Term Ids(IEnumerable<Term> ids) => Cons.From(ids.OrderBy(x => ((Integer)x).Value));
    async Task<Term> Wall(string key)
    {
        var rows = Cons.Items(await Stats(key)).Cast<TupleTerm>().ToArray();
        return Ids(rows.Select(x =>
        {
            var active = ((Integer)x.Items[1]).Value;
            Check(active >= 0 && active <= ((Integer)x.Items[2]).Value, "wall time");
            return x.Items[0];
        }));
    }
    async Task<Term> Profile()
    {
        var entries = Cons.Items(await Stats("microstate_accounting")).Cast<MapTerm>().ToArray();
        Term Workers(string type) => Ids(entries.Where(x => x.Get(A("type")).Equals(A(type))).Select(x=>x.Get(A("id"))));
        return Tuple(await Wall("scheduler_wall_time"),await Wall("scheduler_wall_time_all"),
            Workers("dirty_cpu_scheduler"),Workers("dirty_io_scheduler"),I(Cons.Items(await Stats("run_queue_lengths_all")).Count()));
    }
    try
    {
        Equal(start,await State());
        foreach (var row in rows)
        {
            Term result;
            try
            {
                result = Tuple(A("return"),await Set(row.Items[0],row.Items[1]));
            }
            catch (ErlangException error)
            {
                Term stack = strict ? error.StackTraceTerm : Cons.From(Cons.Items(error.StackTraceTerm)
                    .Where(x=>x is TupleTerm { Items: [Atom { Name:"erlang" },Atom { Name:"system_flag" },_,_] }));
                result = Tuple(A(error.ExceptionClass),error.Reason,stack);
            }
            Equal(row.Items[2],result);
            await Settle(((TupleTerm)row.Items[3]).Items[3]);
            Equal(row.Items[3],await State());
        }
        Equal(start,await State());
        Equal(A("false"),await Set(A("scheduler_wall_time"),A("true")));
        Equal(A("false"),await Set(A("microstate_accounting"),A("true")));
        Equal(reference.Items[2],await Profile());
        Equal(I(cpu),await Set(A(dirty),I(1)));
        await Settle(I(1));
        Equal(reference.Items[2],await Profile());
        Equal(I(1),await Set(A(dirty),I(cpu)));
        await Settle(I(cpu));
        Equal(reference.Items[2],await Profile());
        Equal(A("true"),await Set(A("microstate_accounting"),A("false")));
        Equal(A("true"),await Set(A("scheduler_wall_time"),A("false")));
        Equal(start,await State());
    }
    catch (Exception error)
    {
        failure = error;
        if (error is ErlangException guest) Console.Error.WriteLine($"{guest.ExceptionClass}:{guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(45)));
if (failure is not null) throw new InvalidOperationException(profile,failure);
if (strict) runtime.AssertManagedOnly();
Console.WriteLine($"ok {mode} profile={start} transitions={rows.Length} accounting=3");
