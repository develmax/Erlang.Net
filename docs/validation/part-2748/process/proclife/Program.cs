using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="proc_events";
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
Atom B(bool value)=>A(value?"true":"false");

async ValueTask<Term> Wait(ProcessContext c)
{
    Equal(A("release"),await Receive(c),"release");
    return A("ok");
}

async ValueTask<Term> Worker(ProcessContext c,IReadOnlyList<Term> args)
{
    var origin=A("proc_origin");
    string mode=((Atom)args[0]).Name;
    Term Rejection(string tag)=>Tuple(A("rejected"),A(tag));
    ValueTask<Term> Reject(string tag,Term reason)=>Proc(c,"init_fail",Rejection(tag),reason);
    switch(mode)
    {
        case "ack":case "ack_parent":
        {
            var result=Tuple(A("accepted"),c.Self);
            var answer=mode=="ack"?await Proc(c,"init_ack",result):await Proc(c,"init_ack",origin,result);
            Equal(A("ok"),answer,"ack");
            return await Wait(c);
        }
        case "reject":return await Reject("explicit",Tuple(A("exit"),A("normal")));
        case "reject_parent":return await Proc(c,"init_fail",origin,Rejection("parent"),
            Tuple(A("exit"),Tuple(A("shutdown"),A("not_started"))));
        case "reject_error":return await Reject("error",Tuple(A("error"),A("rejected")));
        case "reject_throw":return await Reject("throw",Tuple(A("throw"),A("rejected")));
        case "reject_raise":return await Reject("raise",Tuple(A("error"),A("rejected"),
            List(Tuple(A("given"),A("location"),I(0),Nil.Value))));
        case "reject_invalid":return await Reject("invalid",Tuple(A("strange"),A("bad"),Nil.Value));
        case "reject_shape":return await Reject("shape",A("malformed"));
        case "normal":return A("ok");
        case "exit_normal":return await Call(c,"exit",A("normal"));
        case "shutdown":return await Call(c,"exit",A("shutdown"));
        case "shutdown_term":return await Call(c,"exit",Tuple(A("shutdown"),A("incomplete")));
        case "timed":return await Wait(c);
        case "invalid":
            await Call(c,"send",origin,Tuple(A("waiting"),c.Self));
            return await Wait(c);
        default:throw new InvalidOperationException(mode);
    }
}
if(!beam)runtime.Modules.Register(module,"init",1,Worker);

async ValueTask<Term> Active(ProcessContext c,Pid pid,bool linked,bool monitored)
{
    Equal(linked?List(pid):Nil.Value,await Read(c,c.Self,"links"),"links");
    Equal(linked?List(c.Self):Nil.Value,await Read(c,pid,"links"),"inbound links");
    Equal(monitored?List(Tuple(A("process"),pid)):Nil.Value,await Read(c,c.Self,"monitors"),"monitors");
    Equal(monitored?List(c.Self):Nil.Value,await Read(c,pid,"monitored_by"),"observers");
    return Tuple(A("active"),B(linked),B(monitored));
}
async ValueTask<Term> Closed(ProcessContext c)
{
    Equal(Nil.Value,await Read(c,c.Self,"links"),"links after");
    Equal(Nil.Value,await Read(c,c.Self,"monitors"),"monitors after");
    return A("closed");
}
async ValueTask<Term> Collect(ProcessContext c,Pid? pid,bool linked,Term monitor)
{
    Term exit=A("none"),down=A("none");
    if(linked)
    {
        var note=await c.ReceiveAsync(v=>v is TupleTerm{Items:[Atom{Name:"EXIT"},Pid child,_]} t&&child.Equals(pid)?t:null,timeout);
        exit=note?.Items[2]??throw new TimeoutException("missing EXIT");
    }
    if(!monitor.Equals(A("none")))
    {
        var note=await c.ReceiveAsync(v=>v is TupleTerm{Items:[Atom{Name:"DOWN"},ReferenceTerm m,
                Atom{Name:"process"},Pid child,_]} t && (monitor.Equals(A("unknown"))||monitor.Equals(m))
                && (pid==null||pid.Equals(child))?t:null,timeout);
        down=note?.Items[4]??throw new TimeoutException("missing DOWN");
    }
    await Closed(c);
    var left=await c.ReceiveAsync<Term>(v=>v,TimeSpan.Zero);
    Check(left==null,$"extra mail {left}");
    return Tuple(exit,down);
}

async Task<Term> Run(ProcessContext c,TupleTerm request)
{
    string name=((Atom)request.Items[0]).Name;
    int arity=(int)((Integer)request.Items[1]).Value;
    var kind=(Atom)request.Items[2];
    Term options=request.Items[4];
    if(kind.Name is "parent" or "direct")
    {
        Equal(A("true"),await Call(c,"register",A("proc_origin"),c.Self),"sender");
        await Call(c,"put",A("$ancestors"),request.Items[3]);
        Term response;
        try{response=Tuple(A("ready"),await Proc(c,name,Cons.Items(options).ToArray()));}
        catch(ErlangException e)
        {
            Term Shape(Term frame)
            {
                if(frame is TupleTerm{Items:[Atom{Name:"erlang"},Atom{Name:"send"},
                    Cons{Head:var parent,Tail:Cons{Head:TupleTerm{Items:[var tag,Pid sender,var message]},Tail:Nil}},var location]}
                    &&sender.Equals(c.Self))
                    return Tuple(A("erlang"),A("send"),List(parent,Tuple(tag,A("caller"),message)),location);
                return frame;
            }
            response=Tuple(A("exception"),A(e.ExceptionClass),e.Reason,Cons.From(Cons.Items(e.StackTraceTerm).Select(Shape)));
        }
        if(kind.Name=="direct")
            Equal(Tuple(A(name=="init_ack"?"ack":"nack"),c.Self,A("reply")),await Receive(c),"delivery");
        Check(await c.ReceiveAsync<Term>(v=>v,TimeSpan.Zero)==null,"unexpected delivery");
        return response;
    }
    if(kind.Name=="guard")
    {
        try{return await Proc(c,name,Cons.Items(options).ToArray());}
        catch(ErlangException e){return Tuple(A("exception"),A(e.ExceptionClass),e.Reason,e.StackTraceTerm);}
    }
    await Call(c,"process_flag",A("trap_exit"),A("true"));
    Equal(A("true"),await Call(c,"register",A("proc_origin"),c.Self),"controller");
    Term[] sentinels=[A("before_start"),Tuple(A("ack"),A("unrelated"),A("other")),
        Tuple(A("DOWN"),A("unrelated"),A("process"),A("wrong"),A("normal"))];
    foreach(var item in sentinels)runtime.Send(c.Self,item);
    Term[] args=[A(module),A("init"),List(kind),request.Items[3],options];
    Term result;
    ErlangException? error=null;
    try{result=await Proc(c,name,args[..arity]);}
    catch(ErlangException e){error=e;result=A("exception");}
    foreach(var item in sentinels)
        Equal(item,await c.ReceiveAsync<Term>(v=>v.Equals(item)?v:null,TimeSpan.Zero)
            ??throw new InvalidOperationException("missing sentinel"),"sentinel");
    bool linked=name=="start_link"||Cons.Items(options).Any(v=>v.Equals(A("link")));
    if(kind.Name=="invalid"&&error!=null)
    {
        var note=await Receive(c);
        if(note is not TupleTerm{Items:[Atom{Name:"waiting"},Pid child]})
            throw new InvalidOperationException($"wrong first message {note}");
        var state=await Active(c,child,linked,true);
        runtime.Send(child,A("release"));
        return Tuple(A("exception"),A(error.ExceptionClass),error.Reason,error.StackTraceTerm,state,
            await Collect(c,child,linked,A("unknown")));
    }
    if(error!=null)return Tuple(A("exception"),A(error.ExceptionClass),error.Reason,error.StackTraceTerm);
    Term monitor=A("none");
    if(name=="start_monitor")
    {
        if(result is not TupleTerm{Items:[var value,ReferenceTerm reference]})
            throw new InvalidOperationException($"missing reference {result}");
        result=value;
        monitor=reference;
    }
    if(result is TupleTerm{Items:[Atom{Name:"accepted"},Pid pid]})
    {
        var state=await Active(c,pid,linked,monitor is ReferenceTerm);
        runtime.Send(pid,A("release"));
        return Tuple(A("ready"),A("accepted"),state,await Collect(c,pid,linked,monitor));
    }
    return Tuple(A("ready"),result,await Closed(c),await Collect(c,null,false,monitor));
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
        case "ready":ready++;break;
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
if(strict)runtime.AssertManagedOnly();

Check(mismatches==0&&expected.Length==323&&ready==221&&errors==102,
    $"rows={expected.Length} success={ready} stacks={errors} mismatches={mismatches}");
Console.WriteLine($"ok {mode} rows={expected.Length} success={ready} stacks={errors}");
