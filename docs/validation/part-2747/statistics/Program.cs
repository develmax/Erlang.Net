using Erlang;
using static Erlang.Term;

string lane=args[0], data=Path.GetFullPath(args[1]);
bool strict=lane is "strict" or "strict-service";
bool service=lane is "strict-service" or "beam-service";
if (lane is not ("strict" or "beam" or "strict-service" or "beam-service")) throw new ArgumentException(lane);
string profile=args[2];
if(profile is "reductions" or "io-trace")
{
    await ExtraStatistics.Run(lane,data,profile,strict,service);
    return;
}
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,profile+".etf")));
var config=(TupleTerm)reference.Items[0];
int normal=(int)((Integer)config.Items[0]).Value,cpu=(int)((Integer)config.Items[1]).Value,io=(int)((Integer)config.Items[2]).Value;
void Check(bool condition,string text)
{
    if (!condition) throw new InvalidOperationException($"{lane}: {text}");
}
void Equal(Term expected,Term actual) => Check(expected.Equals(actual), $"expected {expected}, got {actual}");
const string module="statistics_protocol";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] {data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"engine");
}
var choices=new List<RuntimeModuleSelection> {
    strict ? RuntimeModuleSelection.Managed("erlang")
        : RuntimeModuleSelection.BeamWithRegistryImports(module,File.ReadAllBytes(Path.Combine(data,module+".beam")),[])
};
if (service)
{
    foreach (string name in new[]{"erts_internal","gen_server","maps","lists","sys","gen","proc_lib"})
        choices.Add(RuntimeModuleSelection.Managed(name));
    choices.Add(RuntimeModuleSelection.Managed("kernel_refc",["erts_internal","gen_server","maps"]));
}
var selection=new RuntimeLibrarySelection(choices);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions(bootstrapFileSystem:true) {
        ManagedOnly=strict,DirtyCpuSchedulerCount=cpu,DirtyIoSchedulerCount=io
    },CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single(m=>m.Module==(strict?"erlang":module));
Check(strict ? source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    : source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"source");
Check(vm.LibrarySelection.Modules.Count==choices.Count && vm.LibrarySelection.Modules.All(m=>
    choices.Single(c=>c.Module==m.Module).Backend==m.Backend &&
    (m.Backend==RuntimeModuleBackend.Beam?m.InputSha256 is not null:m.InputSha256 is null && m.ManagedAssemblies.Count>0)),
    "startup identities");
Exception? failure=null;
var snapshots=Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
var invalid=Cons.Items(reference.Items[2]).Cast<TupleTerm>().ToArray();
var operations=Cons.Items(reference.Items[3]).Cast<TupleTerm>().ToArray();
var observed=new List<Term>();
var bad=new List<Term>();
var actions=new List<Term>();
var diagnostics=new List<object>();
void Clr(string phase)
{
    diagnostics.Add(new {
        phase,
        allocatedBytes=GC.GetTotalAllocatedBytes(precise:true),
        liveBytesEstimate=GC.GetTotalMemory(forceFullCollection:false),
        collections=Enumerable.Range(0,GC.MaxGeneration+1).Select(GC.CollectionCount).ToArray(),
        stopwatch=System.Diagnostics.Stopwatch.GetTimestamp(),
        stopwatchFrequency=System.Diagnostics.Stopwatch.Frequency
    });
}
var actor=vm.Spawn(async context =>
{
    ValueTask<Term> Bif(string name,params Term[] values) => vm.Modules.Call(context,"erlang",name,values);
    ValueTask<Term> Wrapper(string name,params Term[] values) => vm.Modules.Call(context,module,name,values);
    ValueTask<Term> Flag(Term key,Term value) => strict?Bif("system_flag",key,value):Wrapper("flag",key,value);
    ValueTask<Term> Query() => strict
        ? Bif("process_info",context.Self,List(A("status"),A("message_queue_len"),A("messages")))
        : Wrapper("query");
    async ValueTask<Term> Read(Term key)
    {
        if(strict) return await Bif("statistics",key);
        var response=(TupleTerm)await Wrapper("sample",key);
        Equal(A("ok"),response.Items[0]);
        return response.Items[1];
    }
    async Task Snapshot(string phase)
    {
        var refRow=snapshots[observed.Count];
        Equal(A(phase),refRow.Items[0]);
        var values=new List<Term>();
        foreach(var pair in Cons.Items(refRow.Items[1]).Cast<TupleTerm>())
        {
            var key=pair.Items[0];
            values.Add(Tuple(key,await Read(key)));
        }
        Check(values.Count==20 && values.Cast<TupleTerm>().Select(v=>v.Items[0]).Distinct().Count()==20,"selector coverage");
        observed.Add(Tuple(A(phase),Cons.From(values)));
        Clr(phase);
    }
    async Task Malformed(string phase)
    {
        foreach(var item in invalid.Where(x=>x.Items[0].Equals(A(phase))))
        {
            Term key=item.Items[1],result;
            try
            {
                result=Tuple(A("accepted"),await Read(key));
            }
            catch(ErlangException ex)
            {
                result=Tuple(A(ex.ExceptionClass),ex.Reason,ex.StackTraceTerm);
            }
            bad.Add(Tuple(A(phase),key,result));
        }
    }
    async Task Change()
    {
        var operation=operations[actions.Count];
        Equal(A("flag"),operation.Items[0]);
        var key=operation.Items[1];
        var value=operation.Items[2];
        actions.Add(Tuple(A("flag"),key,value,await Flag(key,value)));
    }
    async Task Mark()
    {
        var msg=A("unrelated");
        Equal(msg,await Bif("send",context.Self,msg));
        var control=Tuple(A("flag"),A("microstate_accounting"),A("reset"),
                          await Flag(A("microstate_accounting"),A("reset")));
        var during=await Query();
        var next=await context.ReceiveAsync<Term>(v=>msg.Equals(v)?v:null,TimeSpan.FromSeconds(5));
        Equal(msg,next??Nil.Value);
        actions.Add(Tuple(A("marker"),control,during,await Query()));
    }
    async Task Port()
    {
        var op=operations[actions.Count];
        Equal(A("io"),op.Items[0]);
        var port=await Bif("open_port",Tuple(A("spawn"),A("ram_file_drv")),List(A("binary")));
        var baseline=await Read(A("io"));
        var samples=new List<Term>();
        foreach(var referenceRow in Cons.Items(op.Items[2]).Cast<TupleTerm>())
        {
            var command=referenceRow.Items[0];
            Equal(A("true"),await Bif("port_command",port,command));
            var reply=(TupleTerm)(await context.ReceiveAsync<Term>(m=>m,TimeSpan.FromSeconds(5))
                ?? throw new TimeoutException("port response"));
            Equal(port,reply.Items[0]);
            var envelope=(TupleTerm)reply.Items[1];
            Equal(A("data"),envelope.Items[0]);
            var ioSample=await Read(A("io"));
            samples.Add(Tuple(command,envelope.Items[1],await Bif("port_info",port,A("input")),
                await Bif("port_info",port,A("output")),ioSample));
        }
        Equal(A("true"),await Bif("port_close",port));
        actions.Add(Tuple(A("io"),baseline,Cons.From(samples),await Read(A("io"))));
    }
    try
    {
        if(service)
        {
            var start=await vm.Modules.Call(context,"kernel_refc","start_link");
            Check(start is TupleTerm { Items:[Atom{Name:"ok"},Pid]},"start_link");
        }
        Equal(config.Items[0],await Bif("system_info",A("schedulers")));
        Equal(config.Items[1],await Bif("system_info",A("dirty_cpu_schedulers")));
        Equal(config.Items[2],await Bif("system_info",A("dirty_io_schedulers")));
        await Snapshot("initial");
        await Malformed("initial");
        await Mark();
        await Snapshot("idle_reset");
        await Change();await Change();await Change();await Change();
        await Snapshot("enabled");
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        await Port();
        actions.Add(Tuple(A("bump"),strict?await Bif("bump_reductions",I(4000)):await Wrapper("bump",I(4000))));
        actions.Add(Tuple(A("collect"),strict?await Bif("garbage_collect"):await Wrapper("collect")));
        await Snapshot("work");
        await Mark();
        await Snapshot("enabled_reset");
        await Change();
        await Snapshot("offline");
        await Change();
        await Snapshot("restored");
        await Change();await Change();await Change();await Change();
        await Snapshot("disabled");
        await Mark();
        await Snapshot("final_reset");
        await Malformed("final_reset");
        if(service)
        {
            Equal(A("ok"),await vm.Modules.Call(context,"gen_server","stop",A("kernel_refc")));
            Equal(A("undefined"),await Bif("whereis",A("kernel_refc")));
        }
    }
    catch (Exception error)
    {
        failure=error;
        Console.Error.WriteLine($"observed {observed.Count}, errors {bad.Count}, actions {actions.Count}");
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(120)));
string output=Path.Combine(data,$"{lane}-{profile}");
File.WriteAllBytes(output+".etf",ExternalTermFormat.Encode(Tuple(config,Cons.From(observed),Cons.From(bad),Cons.From(actions))));
File.WriteAllText(output+"-clr.json",System.Text.Json.JsonSerializer.Serialize(diagnostics));
if (failure is not null) throw new InvalidOperationException(lane,failure);
Check(observed.Count==9 && bad.Count==52 && actions.Count==16,"full matrix");
if (strict)
{
    vm.AssertManagedOnly();
    Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Erlang.Runtime.Beam"),"interpreter loaded");
}
Console.WriteLine($"ok {lane} samples={observed.Count*20} invalid={bad.Count} actions={actions.Count}");
