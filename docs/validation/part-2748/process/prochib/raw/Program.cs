using System.Numerics;
using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="proc_pause";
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
string[] managed=["erlang","lists","proc_lib","logger","logger_config","ets","persistent_term"];
var selections=managed.Select(m=>m=="logger_config"?RuntimeModuleSelection.Managed(m,["erlang","ets","lists","persistent_term"]):RuntimeModuleSelection.Managed(m)).ToList();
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
ValueTask<Term> Proc(ProcessContext c,string f,params Term[] args)=>runtime.Modules.Call(c,"proc_lib",f,args);
ValueTask<Term> Call(ProcessContext c,string f,params Term[] args)=>runtime.Modules.Call(c,"erlang",f,args);
async ValueTask<Term> Receive(ProcessContext c)=>await c.ReceiveAsync<Term>(x=>x,timeout)??throw new TimeoutException();
async ValueTask<Term> Read(ProcessContext c,Pid pid,string field)
{
    var info=(TupleTerm)await Call(c,"process_info",pid,A(field));
    Equal(A(field),info.Items[0],"field");
    return info.Items[1];
}
async ValueTask<Term> Hibernate(ProcessContext c,Term payload)=>await Proc(c,"hibernate",A(module),A("wake"),List(payload));

async ValueTask<Term> Enter(ProcessContext c,IReadOnlyList<Term> args)
{
    var initial=(TupleTerm)await Call(c,"get",A("$initial_call"));
    int arity=Environment.GetEnvironmentVariable("PROFILE")=="dynamic"?(int)((Integer)initial.Items[2]).Value:0;
    await Call(c,"put",A("kept"),Tuple(A("present"),I(42+arity)));
    Equal(A("ok"),await Proc(c,"set_label",Tuple(A("sleep"),I(17+arity))),"set label");
    return await Hibernate(c,args[0]);
}

async ValueTask<Term> Sleep(ProcessContext c,IReadOnlyList<Term> args)
{
    var first=await Receive(c);
    if(first is not TupleTerm{Items:[Atom{Name:"sleep"},var payload]})throw new InvalidOperationException($"sleep {first}");
    return await Enter(c,[payload]);
}

async ValueTask<Term> Wake(ProcessContext c,IReadOnlyList<Term> args)
{
    var first=await Receive(c);
    if(first.Equals(A("again")))return await Hibernate(c,args[0]);
    Equal(A("wake"),first,"wake");
    Equal(A("sentinel"),await Receive(c),"sentinel");
    await Call(c,"send",A("proc_origin"),Tuple(A("resumed"),c.Self,args[0],
        await Call(c,"get",A("$ancestors")),await Call(c,"get",A("$initial_call")),
        await Call(c,"get",A("kept")),await Proc(c,"get_label",c.Self),
        await Call(c,"process_info",c.Self,A("initial_call"))));
    Equal(A("release"),await Receive(c),"release");
    return A("ok");
}
if(!beam)
{
    runtime.Modules.Register(module,"enter",1,Enter);
    runtime.Modules.Register(module,"sleep",0,Sleep);
    runtime.Modules.Register(module,"wake",1,Wake);
}

async ValueTask<Term> Payload(ProcessContext c,string kind)
{
    Term[] Sequence(int size)=>Enumerable.Range(1,size).Select(i=>(Term)I(i)).ToArray();
    BitString Bytes(int size)=>new BitString(Enumerable.Repeat((byte)73,size).ToArray());
    switch(kind)
    {
        case "empty":return Nil.Value;
        case "atom":return A("even");
        case "negative":return I(-39);
        case "small":return I(1L<<58);
        case "large":return I(1L<<59);
        case "huge":return new Integer(-(BigInteger.One<<130));
        case "real":return new FloatTerm(3.25);
        case "pid":return c.Self;
        case "reference":return await Call(c,"make_ref");
        case "external":return await Call(c,"make_fun",A(module),A("sleep"),I(0));
        case "list":return List(Sequence(8));
        case "improper":return new Cons(A("head"),A("tail"));
        case "long_list":return List(Sequence(160));
        case "tuple":return Tuple(Sequence(16));
        case "nested":return Tuple(A("nested"),List(Sequence(4)));
        case "repeated":var shared=List(Sequence(4));return Tuple(shared,shared);
        case "map":return new MapTerm(Sequence(5).Select(n=>new KeyValuePair<Term,Term>(n,Tuple(A("field"),n))));
        case "bytes":return Bytes(3);
        case "small_binary":return Bytes(64);
        case "large_binary":return Bytes(512);
        case "sub_binary":return Bytes(512).SliceBits(64,127*8);
        case "partial":return new BitString([0x70],4);
        case "empty_tuple":return Tuple();
        default:throw new InvalidOperationException(kind);
    }
}

async ValueTask<TupleTerm> Launch(ProcessContext c,string operation,Term payload)
{
    var image=A(module);
    var root=A("proc_lib");
    var origin=A("proc_origin");
    var prior=List(A("prior"));
    var opts=List(A("monitor"));
    async ValueTask<TupleTerm> Start(string name,params Term[] args)=>(TupleTerm)await Call(c,"spawn_monitor",root,A(name),List(args));
    switch(operation)
    {
        case "hibernate":case "wake_up":return await Start(operation,image,A("wake"),List(payload));
        case "init_mfa":return await Start("init_p",origin,prior,image,A("enter"),List(payload));
        case "spawn_mfa":return (TupleTerm)await Proc(c,"spawn_opt",image,A("enter"),List(payload),opts);
        case "init_fun":case "spawn_fun":
            var callback=await Call(c,"make_fun",image,A("sleep"),I(0));
            var result=operation=="init_fun"?await Start("init_p",origin,prior,callback):(TupleTerm)await Proc(c,"spawn_opt",callback,opts);
            runtime.Send((Pid)result.Items[0],Tuple(A("sleep"),payload));
            return result;
        default:throw new InvalidOperationException(operation);
    }
}

async ValueTask<Term> SleepInfo(ProcessContext c,Pid pid)
{
    var keys=List(A("status"),A("current_function"));
    var waiting=List(Tuple(A("status"),A("waiting")),Tuple(A("current_function"),Tuple(A("erlang"),A("hibernate"),I(3))));
    var watch=Stopwatch.StartNew();
    while(true)
    {
        var current=await Call(c,"process_info",pid,keys);
        if(current.Equals(waiting))break;
        if(current.Equals(A("undefined")))throw new InvalidOperationException($"early exit {await Receive(c)}");
        if(watch.Elapsed>timeout)throw new TimeoutException($"failed to reach hibernation {current}");
        await Task.Delay(1);
    }
    Equal(List(c.Self),await Read(c,pid,"monitored_by"),"monitor");
    Equal(Nil.Value,await Read(c,pid,"links"),"links");
    return await Call(c,"process_info",pid,Cons.From(new[]{"initial_call","status","current_function",
        "current_location","current_stacktrace","stack_size","heap_size","total_heap_size","garbage_collection_info"}.Select(A)));
}

async Task<Term> Run(ProcessContext c,TupleTerm request)
{
    string operation=((Atom)request.Items[0]).Name,kind=((Atom)request.Items[1]).Name;
    Equal(A("true"),await Call(c,"register",A("proc_origin"),c.Self),"controller");
    var payload=await Payload(c,kind);
    var handle=await Launch(c,operation,payload);
    var pid=(Pid)handle.Items[0];
    var reference=(ReferenceTerm)handle.Items[1];
    Term sleeping=operation=="wake_up"?A("direct"):await SleepInfo(c,pid);
    runtime.Send(pid,A("wake"));
    runtime.Send(pid,A("sentinel"));
    var note=await Receive(c);
    if(note is not TupleTerm{Items:[Atom{Name:"resumed"},Pid sender,var value,var ancestors,var initial,var kept,var label,var launch]})
        throw new InvalidOperationException($"resumed {note}");
    Equal(pid,sender,"sender");
    Equal(payload,value,"payload");
    runtime.Send(pid,A("release"));
    Equal(Tuple(A("DOWN"),reference,A("process"),pid,A("normal")),await Receive(c),"completion");
    return Tuple(A("resumed"),sleeping,Tuple(ancestors,initial,kept,label,launch));
}

var expected=Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(data,"oracle.etf"))).Term).Cast<TupleTerm>().ToArray();
var observations=new List<Term>();
int mismatches=0,ready=0,errors=0;
var configured=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var close=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var owner=runtime.Spawn(async c=>
{
    try
    {
        var table=await runtime.Modules.Call(c,"logger_config","new",A("logger"));
        var primary=new MapTerm([new(A("level"),A("emergency"))]);
        Equal(A("ok"),await runtime.Modules.Call(c,"logger_config","set",table,A("primary"),primary),"logger config");
        Equal(A("false"),await runtime.Modules.Call(c,"logger","allow",A("error"),A("proc_lib")),"filtered");
        Equal(A("true"),await runtime.Modules.Call(c,"logger","allow",A("emergency"),A("proc_lib")),"allowed");
        configured.SetResult();
        await close.Task.WaitAsync(c.Cancellation);
    }
    catch(Exception e){configured.TrySetException(e);}
    return A("ok");
});
await configured.Task.WaitAsync(timeout);
try
{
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
    switch(((Atom)((TupleTerm)answer!).Items[0]).Name)
    {
        case "resumed":ready++;break;
        case "exception":errors++;break;

    }
    if(!answer!.Equals(expected[i].Items[1]))
    {
        mismatches++;
        Console.Error.WriteLine($"#{i} {request} expected {expected[i].Items[1]} got {answer}");
    }
}
}
finally
{
    close.TrySetResult();
    Equal(A("normal"),await owner.Completion.WaitAsync(timeout),"logger owner");
}
File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(Cons.From(observations)));
// Probe the same fresh dictionary behavior as the independent OTP worker
// after every original row. Check that it agrees with the local atom index.
var observer=runtime.Spawn(async c=>
{
    async ValueTask<Term> Order(Term first,Term second)
    {
        await Call(c,"erase");
        Equal(A("undefined"),await Call(c,"put",first,A("ok")),"first key");
        Equal(A("undefined"),await Call(c,"put",second,A("ok")),"second key");
        return await Call(c,"get_keys");
    }
    async ValueTask<int> Home(Term key)
    {
        var slots=new List<int>();
        for(int i=0;i<8;i++)
            if(!(await Order(key,I(i))).Equals(await Order(I(i),key)))slots.Add(i);
        if(slots.Count!=1)
            throw new InvalidOperationException($"dictionary key {key} has {slots.Count} observed homes [{string.Join(",",slots)}]");
        return slots.Single();
    }
    try
    {
        for(int i=0;i<8;i++)Check(await Home(I(8+i))==i,"integer home");
        foreach(string key in new[]{"$initial_call","$ancestors","kept","$process_label"})
        {
            int slot=await Home(A(key));
            int ordinal=AtomNameRegistry.IndexOf(key);
            Console.Error.WriteLine($"bucket {key} {ordinal} {slot}");
            Check(slot==(ordinal&7),"atom home");
        }
    }
    catch(Exception error)
    {
        Console.Error.WriteLine($"observer {error}");
        throw;
    }
    return A("ok");
});
Equal(A("normal"),await observer.Completion.WaitAsync(timeout),"dictionary observer");
if(strict)runtime.AssertManagedOnly();

Check(mismatches==0&&expected.Length==138&&ready==138&&errors==0,
    $"rows={expected.Length} success={ready} stacks={errors} mismatches={mismatches}");
Console.WriteLine($"ok {mode} rows={expected.Length}");
