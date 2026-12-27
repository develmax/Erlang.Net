using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0], data=Path.GetFullPath(args[1]);
bool strict=mode=="strict", original=mode is "original" or "original_lists", beamLists=mode is "lists" or "original_lists";
void Check(bool ok,string reason)
{
    if (!ok) throw new InvalidOperationException($"{mode}: {reason}");
}
void Equal(Term expected,Term actual,string reason)=>Check(expected.Equals(actual),$"{reason} expected {expected}, got {actual}");
Check(strict || original || mode is "suite" or "lists","mode");
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(x=>x.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)),"embedded OTP");
    foreach(string path in new[]{data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"original file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"interpreter file");
}
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")));
var api=Cons.Items(reference.Items[0]).Cast<TupleTerm>().Select(x=>(((Atom)x.Items[0]).Name,(int)((Integer)x.Items[1]).Value)).ToHashSet();
var rows=Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
string[] suite=Cons.Items(reference.Items[2]).Cast<Atom>().Select(x=>x.Name).ToArray();
Check(api.Count==6 && api.SetEquals(SchedulerModule.Exports) && SchedulerModule.OtpApplication=="runtime_tools","managed API");
Check(rows.Length==79 && suite.Length==3,"oracle shape");
byte[] Image(string module)=>File.ReadAllBytes(Path.Combine(data,module+".beam"));
RuntimeModuleSelection Original(string module,params string[] dependencies)
    =>RuntimeModuleSelection.BeamWithRegistryImports(module,Image(module),dependencies);
List<RuntimeModuleSelection> modules=[
    original?Original("scheduler","lists"):RuntimeModuleSelection.Managed("scheduler",["lists"]),
    beamLists?Original("lists"):RuntimeModuleSelection.Managed("lists")
];
if (strict) modules.Add(RuntimeModuleSelection.Managed("erlang"));
else modules.Add(Original("scheduler_SUITE","scheduler","lists"));
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules),
    new RuntimeLibraryStartupOptions{ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1},CancellationToken.None);
var actualModules=vm.LibrarySelection.Modules;
Check(actualModules.Count==modules.Count,"selection count");
foreach(var row in actualModules)
{
    var target=modules.Single(m=>m.Module==row.Module);
    Check(row.Backend==target.Backend,"backend "+row.Module);
    if(row.Backend==RuntimeModuleBackend.Beam)
        Check(string.Equals(row.InputSha256,Convert.ToHexString(SHA256.HashData(Image(row.Module))),StringComparison.OrdinalIgnoreCase),"image "+row.Module);
    else Check(row.InputSha256 is null && row.ManagedAssemblies.Count>0,"assembly "+row.Module);
    Console.Error.WriteLine($"{row.Module} {row.Backend} {row.InputSha256} {string.Join(" ",row.ManagedAssemblies)} external={string.Join(",",row.RegistryImports)}");
}
var owner=actualModules.Single(x=>x.Module=="scheduler");
Check(owner.Dependencies.Single(x=>x.Module=="lists").Backend==(beamLists?RuntimeModuleBackend.Beam:RuntimeModuleBackend.Managed),"dependency");
Check(api.SetEquals(owner.Exports.Where(x=>x.Name!="module_info").Select(x=>(x.Name,x.Arity))),"OTP exports");
if(!original)Check(owner.ManagedAssemblies.Any(a=>a.AssemblyName==typeof(SchedulerModule).Assembly.FullName
    && a.ModuleVersionId==typeof(SchedulerModule).Module.ModuleVersionId),"scheduler provider");

var timeout=TimeSpan.FromSeconds(30);
int reports=0;
ProcessHandle? device=strict?null:vm.Spawn(async context=>
{
    while(true)
    {
        Term? request=await context.ReceiveAsync<Term>(x=>x,timeout);
        if (request is Atom{Name:"stop"}) return Nil.Value;
        if (request is not TupleTerm{Items:[Atom{Name:"io_request"},Pid from,var tag,
            TupleTerm{Items:[Atom{Name:"put_chars"},Atom{Name:"unicode"},Atom{Name:"io_lib"},Atom{Name:"format"},var argv]}]})
            throw new InvalidOperationException($"unexpected I/O request {request}");
        var values=Cons.Items(argv).ToArray();
        Check(values.Length==2 && Text(values[0])=="\nU = ~p\n","suite format");
        var printed=Cons.Items(values[1]).Single();
        Check(printed is Cons{Head:TupleTerm{Items:[Atom{Name:"total"},FloatTerm,_]}},"suite result");
        Console.Error.WriteLine($"report {++reports} {printed}");
        vm.Send(from,Tuple(A("io_reply"),tag,A("ok")));
    }
});
async Task Actor(string label,Func<ProcessContext,Task> run)
{
    Exception? failure=null;
    var actor=vm.Spawn(async context=>
    {
        try
        {
            if(device!=null) Check(vm.SetGroupLeader(device.Pid,context.Self),"suite group leader");
            await run(context);
        }
        catch(Exception error)
        {
            if(error is ErlangException guest) Console.Error.WriteLine($"{label} {guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
            failure=error;
        }
        return Nil.Value;
    });
    Equal(A("normal"),await actor.Completion.WaitAsync(timeout),label);
    if(failure!=null) throw new InvalidOperationException(label,failure);
    Console.Error.WriteLine(label+" passed");
}
int errors=0, mismatches=0;
var actual=new List<Term>();
await Actor("vectors",async context=>
{
    for(int i=0;i<rows.Length;i++)
    {
        var row=rows[i];
        Term result;
        try
        {
            var args=Cons.Items(row.Items[0]).ToArray();
            result=Tuple(A("return"),await vm.Modules.Call(context,"scheduler","utilization",args));
        }
        catch(ErlangException failure)
        {
            errors++;
            result=Tuple(A(failure.ExceptionClass),failure.Reason,failure.StackTraceTerm);
        }
        actual.Add(Tuple(row.Items[0],result));
        if(!row.Items[1].Equals(result))
        {
            Console.Error.WriteLine($"#{i} {row.Items[0]} expected {row.Items[1]}, got {result}");
            mismatches++;
        }
    }
    File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(Cons.From(actual)));
});
Console.Error.WriteLine($"mismatches {mismatches}/{rows.Length} errors={errors}");

await Actor("sampling",async context=>
{
    ValueTask<Term> Call(string function, params Term[] terms)=>vm.Modules.Call(context,"scheduler",function,terms);
    ValueTask<Term> Flag(bool enabled)=>vm.Modules.Call(context,"erlang","system_flag",A("scheduler_wall_time"),A(enabled?"true":"false"));
    async Task Disabled()
    {
        Equal(A("undefined"),await Call("get_sample"),"get_sample");
        Equal(A("undefined"),await Call("get_sample_all"),"get_sample_all");
    }
    await Disabled();
    int normal=(int)((Integer)await vm.Modules.Call(context,"erlang","system_info",A("schedulers"))).Value;
    Check(normal==int.Parse(Environment.GetEnvironmentVariable("DOTNET_PROCESSOR_COUNT")!),"worker count");
    void Verify(Term sample,bool all)
    {
        var pair=(TupleTerm)sample;
        Equal(A(all?"scheduler_wall_time_all":"scheduler_wall_time"),pair.Items[0],"sample kind");
        var values=Cons.Items(pair.Items[1]).Cast<TupleTerm>().ToArray();
        Check(values.Length==normal+(all?2:1),"sample length");
        for(int i=0;i<values.Length;i++)
        {
            var row=values[i];
            Equal(A(i<normal?"normal":i==normal?"cpu":"io"),row.Items[0],"tag");
            Equal(I(i+1),row.Items[1],"id");
            Check(row.Items[2] is Integer a && row.Items[3] is Integer t && a.Value>=0 && t.Value>=a.Value,"ticks");
        }
    }
    vm.Send(context.Self,A("sentinel"));
    var timer=Stopwatch.StartNew();
    Term timed=await Call("utilization",I(1));
    Check(timer.Elapsed>=TimeSpan.FromMilliseconds(995),"early timeout");
    Check(Cons.Items(timed).Any(row=>row is TupleTerm{Items:[Atom{Name:"cpu"},_,FloatTerm,_]}),"timed CPU row");
    Equal(A("sentinel"),(await context.ReceiveAsync<Term>(x=>x,TimeSpan.Zero))!,"stored mail");
    await Disabled();
    var first=await Call("sample_all");
    Verify(first,true);
    Verify(await Call("sample"),false);
    Verify(await Call("get_sample"),false);
    Verify(await Call("get_sample_all"),true);
    Check(Cons.Items(await Call("utilization",first)).Any(row=>row is TupleTerm{Items:[Atom{Name:"io"},_,FloatTerm,_]}),"sample IO row");
    Equal(A("true"),await Flag(false),"subscription");
    await Disabled();
    try
    {
        await Call("utilization",I(4294968));
        throw new InvalidOperationException("timeout accepted");
    }
    catch(ErlangException failure) when(failure.Reason.Equals(A("timeout_value"))){}
    Verify(await Call("get_sample"),false);
});
await Actor("owner exit",async context=>Equal(A("undefined"),await vm.Modules.Call(context,"scheduler","get_sample_all"),"retired owner"));
await Actor("resources",async context=>
{
    ValueTask<Term> Call(string function,params Term[] values)=>vm.Modules.Call(context,"scheduler",function,values);
    var fields=new[]{"heap_size","total_heap_size","stack_size","memory","message_queue_len"};
    async Task<Dictionary<string,long>> Snapshot()
    {
        Term data=await vm.Modules.Call(context,"erlang","process_info",context.Self,Cons.From(fields.Select(A)));
        var result=Cons.Items(data).Cast<TupleTerm>().ToDictionary(x=>((Atom)x.Items[0]).Name,x=>(long)((Integer)x.Items[1]).Value);
        Check(result.Count==fields.Length && result["heap_size"]>0 && result["total_heap_size"]>=result["heap_size"]
            && result["stack_size"]>=0 && result["memory"]>0 && result["message_queue_len"]==0,"process memory");
        return result;
    }
    Equal(A("undefined"),await Call("get_sample_all"),"resource start");
    var before=await Snapshot();
    const int iterations=32;
    var timer=Stopwatch.StartNew();
    long allocated=GC.GetTotalAllocatedBytes(precise:true);
    for(int i=0;i<iterations;i++)
    {
        var first=await Call("sample_all");
        var next=await Call("get_sample_all");
        var value=await Call("utilization",first,next);
        Check(Cons.Items(value).Count(x=>x is TupleTerm {Items:[Atom {Name:"io"},_,FloatTerm,_]})==1,"IO row");
    }
    long clrBytes=GC.GetTotalAllocatedBytes(precise:true)-allocated;
    double elapsedMilliseconds=timer.Elapsed.TotalMilliseconds;
    Check(clrBytes>0 && elapsedMilliseconds>0,"allocation and elapsed observation");
    var active=await Snapshot();
    Equal(A("true"),await vm.Modules.Call(context,"erlang","system_flag",A("scheduler_wall_time"),A("false")),"resource release");
    Equal(A("undefined"),await Call("get_sample_all"),"single subscription");
    Equal(A("true"),await vm.Modules.Call(context,"erlang","garbage_collect"),"guest collection");
    var collected=await Snapshot();
    File.WriteAllText(Path.Combine(data,"resources.json"),System.Text.Json.JsonSerializer.Serialize(
        new {iterations,before,active,collected,clrBytes,elapsedMilliseconds}));
    Console.Error.WriteLine($"resources iterations={iterations} clr_bytes={clrBytes} elapsed_ms={elapsedMilliseconds}");
});
if(!strict)
{
    foreach(string function in suite)
        await Actor(function,async context=>Equal(A("ok"),await vm.Modules.Call(context,"scheduler_SUITE",function,Nil.Value),function));
    vm.Send(device!.Pid,A("stop"));
    Equal(A("normal"),await device.Completion.WaitAsync(timeout),"device");
    Check(reports==12,"suite report count "+reports);
}
else
{
    vm.AssertManagedOnly();
    Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Erlang.Runtime.Beam"),"interpreter");
}
Check(errors==34 && mismatches==0,$"differences {mismatches}, errors {errors}");
Console.WriteLine($"ok {mode} exports={api.Count} vectors={rows.Length} errors={errors} suite={(strict?0:suite.Length)} reports={reports}");
