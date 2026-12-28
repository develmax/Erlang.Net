using System.Numerics;
using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="proc_queue";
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
string[] managed=["erlang","lists","proc_lib"];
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
async ValueTask<Term> Read(ProcessContext c,Pid pid,string field)
{
    var info=(TupleTerm)await Call(c,"process_info",pid,A(field));
    Equal(A(field),info.Items[0],"field");
    return info.Items[1];
}

int locals=int.Parse(Environment.GetEnvironmentVariable("SAVED_LOCALS")!);
Check(locals==0||locals==1,"saved locals");
// This separate fixture declares the worker's actual allocate instruction.
// Both public and internal observations still go through the runtime.
const System.Reflection.BindingFlags members=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
var check=typeof(ProcessRuntime).GetMethod("CheckBeamHeap",members)!.CreateDelegate<Action<ProcessRuntime,ProcessContext,ulong,bool>>();
var enter=typeof(ProcessContext).GetMethod("EnterManagedFrame",members)!.CreateDelegate<Func<ProcessContext,int,IDisposable>>();
async ValueTask<Term> Prepare(ProcessContext c,IReadOnlyList<Term> args)
{
    var parent=(Pid)args[0];
    var moduleName=((Atom)args[1]).Name;
    if(args[3].Equals(A("keep")))
        Equal(A("undefined"),await Call(c,"put",I(0),Tuple(c.Self,args[4])),"dictionary");
    Equal(A("true"),await Call(c,"garbage_collect"),"major");
    for(int i=0;i<(int)((Integer)args[4]).Value;i++)
        Equal(A("true"),await Call(c,"garbage_collect",c.Self,List(Tuple(A("type"),A("minor")))),"minor");
    runtime.Send(parent,A("ready"));
    Equal(A("start"),await Receive(c),"start");
    if(args[2].Equals(A("queued")))
    {
        runtime.Send(c.Self,A("wake"));
        runtime.Send(c.Self,A("sentinel"));
    }
    return await runtime.Modules.Call(c,moduleName,"hibernate",A(module),A("wake"),List(parent));
}

async ValueTask<Term> Wake(ProcessContext c,IReadOnlyList<Term> args)
{
    check(runtime,c,(ulong)locals,true);
    using var frame=enter(c,locals);
    runtime.Send((Pid)args[0],A("awake"));
    if(locals==0)return await Consume(c);
    var parent=(Pid)args[0];
    await Consume(c);
    runtime.Send(parent,Tuple(A("done"),c.Self,await Call(c,"get",I(0))));
    return A("ok");
}

async ValueTask<Term> Consume(ProcessContext c)
{
    if(await c.ReceiveAsync<Term>(x=>x.Equals(A("release"))?x:null,timeout) is null)throw new TimeoutException();
    Equal(A("wake"),await Receive(c),"wake");
    Equal(A("sentinel"),await Receive(c),"sentinel");
    return A("ok");
}

if(!beam)
{
    runtime.Modules.Register(module,"prepare",5,Prepare);
    runtime.Modules.Register(module,"wake",1,Wake);
}

async ValueTask<Term> Info(ProcessContext c,Pid pid,bool sleeping)
{
    var keys=List(A("status"),A("current_function"));
    var watch=Stopwatch.StartNew();
    while(true)
    {
        var current=await Call(c,"process_info",pid,keys);
        if(current.Equals(A("undefined")))throw new InvalidOperationException($"early exit {await Receive(c)}");
        var fields=Cons.Items(current).Cast<TupleTerm>().Select(t=>t.Items[1]).ToArray();
        if(fields[0].Equals(A("waiting"))&&(!sleeping||fields[1].Equals(Tuple(A("erlang"),A("hibernate"),I(3)))))break;
        if(watch.Elapsed>timeout)throw new TimeoutException($"failed waiting for child {current}");
        await Task.Delay(1);
    }
    Equal(List(c.Self),await Read(c,pid,"monitored_by"),"monitor");
    Equal(Nil.Value,await Read(c,pid,"links"),"links");
    return await Call(c,"process_info",pid,List(A("garbage_collection"),A("heap_size"),A("total_heap_size"),A("messages")));
}

async Task<Term> Run(ProcessContext c,TupleTerm request)
{
    var p=request.Items;
    var opts=List(A("monitor"),Tuple(A("min_heap_size"),p[4]),Tuple(A("fullsweep_after"),p[5]),Tuple(A("message_queue_data"),p[6]));
    var handle=(TupleTerm)await Call(c,"spawn_opt",A(module),A("prepare"),List(c.Self,p[0],p[1],p[2],p[3]),opts);
    var pid=(Pid)handle.Items[0];
    var monitor=(ReferenceTerm)handle.Items[1];
    Equal(A("ready"),await Receive(c),"ready");
    var before=await Info(c,pid,false);
    runtime.Send(pid,A("start"));
    Term sleep=A("direct");
    if(p[1].Equals(A("later")))
    {
        sleep=await Info(c,pid,true);
        runtime.Send(pid,A("wake"));
        runtime.Send(pid,A("sentinel"));
    }
    Equal(A("awake"),await Receive(c),"awake");
    var awake=await Info(c,pid,false);
    Term seed=p[2].Equals(A("keep"))?Tuple(pid,p[3]):A("undefined");
    Term dictionary=seed.Equals(A("undefined"))?Nil.Value:List(Tuple(I(0),seed));
    Equal(dictionary,await Read(c,pid,"dictionary"),"dictionary survived");
    runtime.Send(pid,A("release"));
    if(locals==1)Equal(Tuple(A("done"),pid,seed),await Receive(c),"done");
    Equal(Tuple(A("DOWN"),monitor,A("process"),pid,A("normal")),await Receive(c),"down");
    return Tuple(before,sleep,awake);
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
Check(mismatches==0&&expected.Length==192,$"rows={expected.Length} mismatches={mismatches}");
Console.WriteLine($"ok {mode} rows={expected.Length}");
