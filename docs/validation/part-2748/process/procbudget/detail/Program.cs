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
    runtime.Modules.Register(module,"enter",2,Enter);
    runtime.Modules.Register(module,"wake",1,Wake);
}

async ValueTask<(long Count,long Words)> Sample(ProcessContext c)
{
    var stats=(TupleTerm)await Call(c,"statistics",A("garbage_collection"));
    Equal(I(0),stats.Items[2],"reserved");
    return ((long)((Integer)stats.Items[0]).Value,(long)((Integer)stats.Items[1]).Value);
}

Term Delta((long Count,long Words) newer,(long Count,long Words) prior) => Tuple(I(newer.Count-prior.Count),I(newer.Words-prior.Words));

async ValueTask<Term> SleepInfo(ProcessContext c,Pid pid)
{
    var keys=List(A("status"),A("current_function"),A("heap_size"),A("total_heap_size"));
    var watch=Stopwatch.StartNew();
    while(true)
    {
        var current=await Call(c,"process_info",pid,keys);
        if(current.Equals(A("undefined")))return current;
        var values=Cons.Items(current).Cast<TupleTerm>().Select(t=>t.Items[1]).ToArray();
        if(values[0].Equals(A("waiting"))&&values[1].Equals(Tuple(A("erlang"),A("hibernate"),I(3))))
            return Tuple(values[2],values[3]);
        if(watch.Elapsed>timeout)throw new TimeoutException($"failed waiting for child {current}");
        await Task.Delay(1);
    }
}

async Task<Term> Run(ProcessContext c,TupleTerm request)
{
    var limit=new MapTerm([new(A("size"),request.Items[1]),new(A("error_logger"),A("false")),new(A("kill"),A("true"))]);
    var opts=List(A("monitor"),Tuple(A("min_heap_size"),I(233)),Tuple(A("max_heap_size"),limit));
    var handle=(TupleTerm)await Call(c,"spawn_opt",A(module),A("enter"),List(c.Self,request.Items[0]),opts);
    var pid=(Pid)handle.Items[0];
    var monitor=(ReferenceTerm)handle.Items[1];
    Term Down(Term item)
    {
        var reason=((TupleTerm)item).Items[4];
        Equal(Tuple(A("DOWN"),monitor,A("process"),pid,reason),item,"down");
        return reason;
    }
    Equal(A("ready"),await Receive(c),"ready");
    var before=await Sample(c);
    runtime.Send(pid,A("go"));
    var sleep=await SleepInfo(c,pid);
    if(sleep.Equals(A("undefined")))return Tuple(A("stopped"),Down(await Receive(c)));
    var during=await Sample(c);
    runtime.Send(pid,A("wake"));
    var result=await Receive(c);
    if(!result.Equals(A("awake")))return Tuple(sleep,Down(result),Delta(during,before),Delta(await Sample(c),during));
    var after=await Sample(c);
    runtime.Send(pid,A("release"));
    return Tuple(sleep,Down(await Receive(c)),Delta(during,before),Delta(after,during));
}

var expected=Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(data,"oracle.etf"))).Term).Cast<TupleTerm>().ToArray();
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
Check(mismatches==0&&expected.Length==40,$"rows={expected.Length} mismatches={mismatches}");
Console.WriteLine($"ok {mode} rows={expected.Length}");
