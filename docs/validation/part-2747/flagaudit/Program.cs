using Erlang;
using static Erlang.Term;

string lane=args[0], data=Path.GetFullPath(args[1]);
bool strict=lane=="strict";
if (lane is not ("strict" or "beam")) throw new ArgumentException(lane);
string profile=args.Length>=3 ? args[2] : "oracle";
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,profile+".etf")));
void Check(bool condition,string text)
{
    if (!condition) throw new InvalidOperationException($"{lane}: {text}");
}
void Equal(Term expected,Term actual) => Check(expected.Equals(actual), $"expected {expected}, got {actual}");
const string module="flag_protocol";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] {data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"engine");
}
var selection = strict
    ? new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang")])
    : new RuntimeLibrarySelection([RuntimeModuleSelection.BeamWithRegistryImports(module,
        File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { ManagedOnly = strict },CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single();
Check(strict ? source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    : source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"source");
Exception? failure=null;
var rows = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
var observed = new List<Term>();
int errors=0;
int mismatches=0;

var actor=vm.Spawn(async context =>
{
    ValueTask<Term> Bif(string name,params Term[] values) => vm.Modules.Call(context,"erlang",name,values);
    ValueTask<Term> Call(string name,params Term[] values) => vm.Modules.Call(context,strict?"erlang":module,name,values);
    ValueTask<Term> Flag(Term key, Term value) => Call("system_flag",key,value);
    ValueTask<Term> Info(Term key) => Call("system_info",key);
    try
    {
        var dead=vm.Spawn(_=>ValueTask.FromResult<Term>(Nil.Value));
        Equal(A("normal"),await dead.Completion.WaitAsync(TimeSpan.FromSeconds(10)));
        Equal(A("false"),await Bif("is_process_alive",dead.Pid));
        foreach (bool readBeforeExchange in new[] {false,true})
        {
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var target=vm.Spawn(async child=>{await release.Task;return Nil.Value;});
            var key=A("sequential_tracer");
            try
            {
                Equal(A("false"),await Flag(key,Tuple(A("erl_tracer"),target.Pid)));
                Equal(Tuple(key,target.Pid),await Info(key));
            }
            finally {release.TrySetResult();}
            Equal(A("normal"),await target.Completion.WaitAsync(TimeSpan.FromSeconds(10)));
            if (readBeforeExchange) Equal(Tuple(key,A("false")),await Info(key));
            Equal(readBeforeExchange ? A("false") : target.Pid,await Flag(key,A("false")));
        }
        Term ConvertPids(Term value,bool encode)
        {
            if (encode)
            {
                if (value.Equals(context.Self)) return A("$actor");
                if (value.Equals(dead.Pid)) return A("$dead");
            }
            else
            {
                if (value.Equals(A("$actor"))) return context.Self;
                if (value.Equals(A("$dead"))) return dead.Pid;
            }
            if (value is TupleTerm tuple) return Tuple(tuple.Items.Select(v=>ConvertPids(v,encode)).ToArray());
            if (value is Cons cons) return new Cons(ConvertPids(cons.Head,encode),ConvertPids(cons.Tail,encode));
            return value;
        }
        async Task<Term> State(Term key)
        {
            string name=key is Atom atom?atom.Name:"";
            if (profile=="unbound")
            {
                Term notice=A("none");
                if (name=="scheduler_bind_type")
                {
                    var message=(TupleTerm)(await context.ReceiveAsync<Term>(v=>v,TimeSpan.FromSeconds(5))
                        ?? throw new TimeoutException("missing warning"));
                    Check(message.Items.Count==5,"notice arity");
                    Equal(A("log"),message.Items[0]);
                    var meta=(MapTerm)message.Items[4];
                    Equal(context.Self,meta.Get(A("pid")));
                    Equal(await Bif("group_leader"),meta.Get(A("gl")));
                    Check(meta.Entries.Count==4 && ((Integer)meta.Get(A("time"))).Value>0,"notice metadata");
                    notice=Tuple(message.Items[1],message.Items[2],Cons.Items(message.Items[3]).Single(),meta.Get(A("error_logger")));
                }
                return Tuple(await Info(A("schedulers_online")),await Info(A("scheduler_bind_type")),
                    await Info(A("scheduler_bindings")),notice);
            }
            switch (name)
            {
                case "multi_scheduling":
                    return Tuple(await Info(key),await Info(A("multi_scheduling_blockers")),
                        await Info(A("normal_multi_scheduling_blockers")));
                case "fullsweep_after": case "min_heap_size": case "min_bin_vheap_size":
                case "max_heap_size": case "sequential_tracer": case "system_logger":
                case "outstanding_system_requests_limit": case "trace_control_word": case "time_offset":
                case "schedulers_online": case "dirty_cpu_schedulers_online":
                    return await Info(key);
                case "scheduler_wall_time":
                    var timers=await Call("statistics",key);
                    if (timers.Equals(A("undefined"))) return A("disabled");
                    Check(timers is Cons,"wall time list");
                    return A("enabled");
                case "internal_cpu_topology": case "cpu_topology":
                    return Tuple(await Info(Tuple(A("internal_cpu_topology"),A("defined"))),
                        await Info(Tuple(A("cpu_topology"),A("defined"))));
                default: return A("no_query");
            }
        }
        Equal(reference.Items[0],await Info(A("schedulers_online")));
        Equal(I(1),await Info(A("dirty_cpu_schedulers_online")));
        var logger=A("system_logger");
        var undefined=A("undefined");
        var topology=A("internal_cpu_topology");
        var seed=List(Tuple(A("cpu"),I(-1),I(0),I(-1),I(0),I(0),I(0)));
        var original=await Info(logger);
        Equal(original,await Flag(logger,profile=="unbound"?context.Self:undefined));
        var initial=await Info(Tuple(topology,A("used")));
        Equal(initial,await Flag(topology,seed));
        try
        {
            foreach (var row in rows)
            {
                Term key=row.Items[0], value=ConvertPids(row.Items[1],false), result;
                try
                {
                    result=Tuple(A("ok"),await Flag(key,value));
                }
                catch (ErlangException error)
                {
                    errors++;
                    var frames=Cons.Items(error.StackTraceTerm).Cast<TupleTerm>().Where(t=>t.Items[0].Equals(A("erlang")));
                    result=Tuple(A(error.ExceptionClass),error.Reason,Cons.From(frames));
                }
                var actual=(TupleTerm)ConvertPids(Tuple(key,value,result,await State(key)),true);
                observed.Add(actual);
                if (!actual.Equals(row))
                {
                    mismatches++;
                    Console.Error.WriteLine($"case {observed.Count}: expected {row}, observed {actual}");
                }
            }
            if(profile=="unbound")
                Equal(Tuple(A("message_queue_len"),I(0)),await Bif("process_info",context.Self,A("message_queue_len")));
        }
        finally
        {
            await Flag(topology,undefined);
            await Flag(logger,original);
        }
    }
    catch (Exception error)
    {
        failure=error;
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(120)));
File.WriteAllBytes(Path.Combine(data,$"{lane}-{profile}.etf"),ExternalTermFormat.Encode(Tuple(reference.Items[0],Cons.From(observed))));
if (failure is not null) throw new InvalidOperationException(lane,failure);
Check(observed.Count==rows.Length,"incomplete comparison");
if (strict) vm.AssertManagedOnly();
if (profile is "open" or "owners")
{
    Check(profile == "owners" ? rows.Length == 48 && errors == 12 : rows.Length == 25 && errors == 1, "remaining matrix shape");
    Console.WriteLine($"remaining {lane} rows={rows.Length} differences={mismatches}");
    Environment.ExitCode=mismatches==0 ? 0 : 2;
    return;
}
Check(mismatches==0,$"{mismatches} differences in {observed.Count}/{rows.Length} cases");
Check(profile switch {
    "allocators" => rows.Length==96 && errors==44,
    "threshold" => rows.Length==20 && errors==5,
    "unbound" => rows.Length==11 && errors==5,
    _ => rows.Length==423 && errors==276
},"oracle shape");
Console.WriteLine($"ok {lane} rows={rows.Length} errors={errors}");
