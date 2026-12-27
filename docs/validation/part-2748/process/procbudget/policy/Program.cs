using System.Numerics;
using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="proc_budget";
bool beam=mode=="beam",strict=mode=="strict";
var timeout=TimeSpan.FromSeconds(10);
void Check(bool ok,string label)
{
    if(!ok)throw new InvalidOperationException(mode+" "+label);
}
void Equal(Term expected,Term actual,string label)=>Check(expected.Equals(actual),$"{label} expected {expected}, got {actual}");
Check(beam||strict||mode=="managed","mode");
if(strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(r=>r.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)),"embedded resources");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"interpreter");
    foreach(string folder in new[]{data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(folder,"*.beam",SearchOption.AllDirectories).Any(),"original image");
}
byte[] image=beam?File.ReadAllBytes(Path.Combine(data,module+".beam")):[];
string[] managed=["erlang","lists","proc_lib","erts_internal"];
var selections=managed.Select(m=>RuntimeModuleSelection.Managed(m)).ToList();
if(beam)selections.Add(RuntimeModuleSelection.BeamWithRegistryImports(module,image,["erlang","proc_lib"]));
var selection=new RuntimeLibrarySelection(selections);
await using var runtime=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions{ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1},CancellationToken.None);

foreach(string selected in managed)
{
    var source=runtime.LibrarySelection.Modules.Single(m=>m.Module==selected);
    Check(source.Backend==RuntimeModuleBackend.Managed&&source.InputSha256==null,"source "+selected);
    Console.Error.WriteLine($"{source.Module} {source.Backend} {string.Join(" ",source.ManagedAssemblies)}");
}
if(beam)
{
    var source=runtime.LibrarySelection.Modules.Single(m=>m.Module==module);
    Check(source.Backend==RuntimeModuleBackend.Beam&&string.Equals(source.InputSha256,Convert.ToHexString(SHA256.HashData(image)),StringComparison.OrdinalIgnoreCase),"worker");
    Console.Error.WriteLine($"{source.Module} {source.Backend} {source.InputSha256}");
}

ValueTask<Term> Call(ProcessContext c,string f,params Term[] args)=>runtime.Modules.Call(c,"erlang",f,args);
async ValueTask<Term> Receive(ProcessContext c)=>await c.ReceiveAsync<Term>(x=>x,timeout)??throw new TimeoutException();


async ValueTask<Term> Enter(ProcessContext c,IReadOnlyList<Term> args)
{
    var parent=(Pid)args[0];
    if(!args[2].Equals(A("none")))Equal(A("undefined"),await Call(c,"put",I(0),args[2]),"put");
    runtime.Send(parent,A("ready"));
    Equal(A("go"),await Receive(c),"go");
    return await runtime.Modules.Call(c,((Atom)args[1]).Name,"hibernate",A(module),A("wake"),List(parent));
}

async ValueTask<Term> Wake(ProcessContext c,IReadOnlyList<Term> args)
{
    runtime.Send((Pid)args[0],A("awake"));
    Equal(A("wake"),await Receive(c),"wake");
    Equal(A("release"),await Receive(c),"release");
    return A("ok");
}

if(!beam)
{
    runtime.Modules.Register(module,"enter",3,Enter);
    runtime.Modules.Register(module,"wake",1,Wake);
}

async ValueTask<(long Count,long Words)> Sample(ProcessContext c)
{
    var stats=(TupleTerm)await Call(c,"statistics",A("garbage_collection"));
    Equal(I(0),stats.Items[2],"reserved");
    return ((long)((Integer)stats.Items[0]).Value,(long)((Integer)stats.Items[1]).Value);
}

Term Delta((long Count,long Words) newer,(long Count,long Words) prior) => Tuple(I(newer.Count-prior.Count),I(newer.Words-prior.Words));

async ValueTask<Term> SleepInfo(ProcessContext c,Pid pid,bool sleeping)
{
    var keys=List(A("status"),A("current_function"),A("heap_size"),A("total_heap_size"),A("garbage_collection"));
    var watch=Stopwatch.StartNew();
    while(true)
    {
        var current=await Call(c,"process_info",pid,keys);
        if(current.Equals(A("undefined")))return current;
        var values=Cons.Items(current).Cast<TupleTerm>().Select(t=>t.Items[1]).ToArray();
        if(values[0].Equals(A("waiting"))&&(!sleeping||values[1].Equals(Tuple(A("erlang"),A("hibernate"),I(3)))))
            return Tuple(values[2],values[3],values[4]);
        if(watch.Elapsed>timeout)throw new TimeoutException($"failed waiting for child {current}");
        await Task.Delay(1);
    }
}

bool physical=Environment.GetEnvironmentVariable("PROFILE")=="physical";
int physicalCases=0;
object Inspect(Pid pid,string phase)
{
    const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
    static object? Field(object target,string name)=>target.GetType().GetField(name,flags)!.GetValue(target);
    static object? Prop(object target,string name)=>target.GetType().GetProperty(name,flags)!.GetValue(target);
    ProcessContext target;
    lock(Field(runtime,"gate")!)
        target=((Dictionary<Pid,ProcessContext>)Field(runtime,"processes")!)[pid];
    var heap=Prop(target,"TermHeap506")!;
    lock(Prop(heap,"Gate")!)
    {
        var slabs=((System.Collections.IEnumerable)Field(heap,"slabs")!).Cast<object>().ToList();
        var blocks=((System.Collections.IDictionary)Field(heap,"blocks")!).Values.Cast<object>().ToList();
        var frames=((System.Collections.IEnumerable)Field(heap,"frames")!).Cast<object>().ToList();
        Console.Error.WriteLine($"{phase} stamp={Stopwatch.GetTimestamp()} young={Prop(heap,"YoungCapacityWords")} old={slabs.IndexOf(Field(heap,"promotionSpace")!)} aggregate={Prop(heap,"CapacityWords")} physical={Prop(heap,"PhysicalCapacityWords")} used={Field(heap,"occupiedWords")} slabs={slabs.Count} blocks={blocks.Count} frames={frames.Count} borrowed={frames.Count(f=>Prop(f,"BorrowedBlock")!=null)}");
        foreach(var slab in slabs)
        {
            var cells=Prop(slab,"Cells")!;
            Console.Error.WriteLine($"{phase} slab={slabs.IndexOf(slab)} len={Prop(cells,"Length")} free={Prop(slab,"FreeWords")} root={Prop(cells,"RootedTerms526")} hdr={Prop(cells,"RawHeaders526")} loc={Prop(slab,"SourceLocations")} frag={Prop(slab,"BifFragment")}");
        }
        foreach(var block in blocks.Where(b=>!(bool)Prop(Prop(b,"Slab")!, "SourceLocations")!).Take(35))
            Console.Error.WriteLine($"{phase} block={slabs.IndexOf(Prop(block,"Slab")!)} offset={Prop(block,"AllocationOffset526")} len={Prop(block,"AllocationWords526")} published={Prop(block,"AddressPublished")}");
    }
    return heap;
}


async Task Retired(object heap,TupleTerm request)
{
    var property=heap.GetType().GetProperty("CapacityWords",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
    var wait=Stopwatch.StartNew();
    while(property.GetValue(heap) is not long capacity || capacity != 0L)
    {
        if(wait.Elapsed>timeout)throw new TimeoutException("heap retirement");
        await Task.Delay(1);
    }
    Console.Error.WriteLine($"retired {request} stamp={Stopwatch.GetTimestamp()} capacity=0");
}

async Task<Term> Run(ProcessContext c,TupleTerm request)
{
    var p=request.Items;
    var limit=new MapTerm([new(A("size"),p[2]),new(A("error_logger"),A("false")),new(A("kill"),p[4]),new(A("include_shared_binaries"),p[5])]);
    var opts=List(A("monitor"),Tuple(A("min_heap_size"),p[1]),Tuple(A("fullsweep_after"),p[3]),Tuple(A("max_heap_size"),limit));
    int bytes=(int)((Integer)p[6]).Value;
    Term payload=bytes==0?A("none"):new BitString(Enumerable.Repeat((byte)73,bytes).ToArray());
    var handle=(TupleTerm)await Call(c,"spawn_opt",A(module),A("enter"),List(c.Self,p[0],payload),opts);
    var pid=(Pid)handle.Items[0];
    var monitor=(ReferenceTerm)handle.Items[1];
    Term Down(Term item)
    {
        var reason=((TupleTerm)item).Items[4];
        Equal(Tuple(A("DOWN"),monitor,A("process"),pid,reason),item,"down");
        return reason;
    }
    var first=await Receive(c);
    if(!first.Equals(A("ready")))return Tuple(A("init"),Down(first));
    var measured=physical && p[0].Equals(A("proc_lib")) && p[1].Equals(I(233))
        && (bytes==0 ? p[5].Equals(A("false")) : p[2].Equals(I(233))||p[2].Equals(I(317))||p[2].Equals(I(403)));
    object? held=measured?Inspect(pid,$"before {request}"):null;
    if (measured)physicalCases++;
    var before=await Sample(c);
    runtime.Send(pid,A("go"));
    var sleep=await SleepInfo(c,pid,true);
    if(sleep.Equals(A("undefined")))
    {
        var stopped = Tuple(A("stopped"),Down(await Receive(c)),Delta(await Sample(c),before));
        if(held!=null)await Retired(held,request);
        return stopped;
    }
    if(measured)Inspect(pid,$"during {request}");
    var during=await Sample(c);
    runtime.Send(pid,A("wake"));
    var result=await Receive(c);
    if(!result.Equals(A("awake")))
    {
        var killed = Tuple(sleep,Down(result),Delta(during,before),Delta(await Sample(c),during));
        if(held!=null)await Retired(held,request);
        return killed;
    }
    var active=await SleepInfo(c,pid,false);
    if(measured)Inspect(pid,$"active {request}");
    var after=await Sample(c);
    if(measured)
    {
        await Task.Delay(35);
        Inspect(pid,$"retained {request}");
    }
    runtime.Send(pid,A("release"));
    var answer=Tuple(sleep,active,Down(await Receive(c)),Delta(during,before),Delta(after,during));
    if(held!=null)await Retired(held,request);
    return answer;
}

var expected=Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(data,"oracle.etf"))).Term).Cast<TupleTerm>().ToArray();
if(physical)Console.Error.WriteLine($"frequency={Stopwatch.Frequency}");
var observations=new List<Term>();
int mismatches=0;
for(int i=0;i<expected.Length;i++)
{
    var request=(TupleTerm)expected[i].Items[0];
    Term? answer=null;
    Exception? failure=null;
    var actor=runtime.Spawn(async c=>
    {
        try{answer=await Run(c,request);}
        catch(Exception error){failure=error;}
        return Nil.Value;
    });
    Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(25)),$"controller {request}");
    if(failure!=null)
    {
        if(failure is ErlangException guest)Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
        throw new InvalidOperationException($"case {i} {request}",failure);
    }
    observations.Add(Tuple(request,answer!));
    if(!answer!.Equals(expected[i].Items[1]))
    {
        mismatches++;
        Console.Error.WriteLine($"#{i} {request} expected {expected[i].Items[1]} got {answer}");
    }
}
File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(Cons.From(observations)));
if(strict)runtime.AssertManagedOnly();
if(physical)Check(physicalCases==36,$"measured={physicalCases}");
Check(mismatches==0&&expected.Length==288,$"rows={expected.Length} mismatches={mismatches}");
Console.WriteLine($"ok {mode} rows={expected.Length}");

