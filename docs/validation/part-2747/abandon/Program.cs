using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="abandon_worker";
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
var selection=new RuntimeLibrarySelection([beam?RuntimeModuleSelection.BeamWithRegistryImports(module,image,[])
    :RuntimeModuleSelection.Managed("erlang")]);
await using var runtime=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions{ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1},CancellationToken.None);
var provider=runtime.LibrarySelection.Modules.Single();
Check(beam?provider.Module==module&&provider.Backend==RuntimeModuleBackend.Beam&&
    string.Equals(provider.InputSha256,Convert.ToHexString(SHA256.HashData(image)),StringComparison.OrdinalIgnoreCase)
    :provider is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null},"source");
Console.Error.WriteLine($"{provider.Module} {provider.Backend} {provider.InputSha256} {string.Join(" ",provider.ManagedAssemblies)}");
ValueTask<Term> Call(ProcessContext c,string f,params Term[] args)=>runtime.Modules.Call(c,"erlang",f,args);
async ValueTask<Term> Receive(ProcessContext c)=>await c.ReceiveAsync<Term>(x=>x,timeout)??throw new TimeoutException();
if(!beam)runtime.Modules.Register(module,"run",0,async (c,args)=>
{
    var parent=((TupleTerm)await Call(c,"process_info",c.Self,A("parent"))).Items[1];
    runtime.Send((Pid)parent,Tuple(A("ready"),c.Self));
    Equal(A("stop"),await Receive(c),"stop");
    return A("ok");
});
object?[] capture=[runtime,"erts_internal","spawn_request",4,null];
var type=typeof(ProcessRuntime).Assembly.GetType("Erlang.InternalSpawnRequestNative",true)!;
Check((bool)type.GetMethod("TryCapture",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.Invoke(null,capture)!,"capture");
var internalSpawn=(ErlangFunction)capture[4]!;
Term Options(string name)
{
    Term m=A("monitor"),l=A("link"),p=A("priority");
    Term Alias(string option)=>List(Tuple(m,List(Tuple(A("alias"),A(option)))));
    return name switch
    {
        "plain"=>Nil.Value, "link"=>List(l), "monitor"=>List(m), "both"=>List(l,m),
        "priority"=>List(Tuple(m,List(p))),
        "custom"=>List(Tuple(m,List(p,Tuple(A("tag"),Tuple(A("gone"),I(123))))),Tuple(A("reply_tag"),Tuple(A("custom"),I(77)))),
        "alias"=>Alias("explicit_unalias"), "demonitor"=>Alias("demonitor"), "reply_alias"=>Alias("reply_demonitor"),
        "silent"=>List(m,Tuple(A("reply"),A("no"))),
        "error_only"=>List(l,m,Tuple(A("reply"),A("error_only"))),
        "success_only"=>List(m,Tuple(A("reply"),A("success_only"))),
        _=>throw new InvalidOperationException(name)
    };
}
async Task<Term> Run(ProcessContext c,TupleTerm request)
{
    var opts=Options(((Atom)request.Items[1]).Name);
    Term m=A(module),f=A("run"),node=A(runtime.Node),info=List(A("info"));
    Term callback=await Call(c,"make_fun",m,f,I(0));
    runtime.Send(c.Self,A("sentinel"));
    Term submitted=request.Items[0] switch
    {
        Atom{Name:"internal"}=>await internalSpawn(c,[m,f,Nil.Value,opts]),
        Integer n=>(int)n.Value switch
        {
            2=>await Call(c,"spawn_request",callback,opts),
            3=>await Call(c,"spawn_request",node,callback,opts),
            4=>await Call(c,"spawn_request",m,f,Nil.Value,opts),
            5=>await Call(c,"spawn_request",node,m,f,Nil.Value,opts),
            _=>throw new InvalidOperationException()
        },
        _=>throw new InvalidOperationException()
    };
    var reference=(ReferenceTerm)submitted;
    Term early=await Call(c,"spawn_request_abandon",reference);
    Term second=await Call(c,"spawn_request_abandon",reference);
    Term removed=await Call(c,"demonitor",reference,info);
    Term again=await Call(c,"demonitor",reference,info);
    Term alias=await Call(c,"unalias",reference);
    Equal(A("false"),early,"early "+request);
    Equal(A("sentinel"),await Receive(c),"order");
    Term reply=A("none"),order=A("suppressed");
    var first=(TupleTerm)await Receive(c);
    Pid pid;
    if(first.Items.Count==4)
    {
        reply=first.Items[0];order=A("ordinary");
        pid=(Pid)first.Items[3];
        Equal(Tuple(reply,reference,A("ok"),pid),first,"reply");
        first=(TupleTerm)await Receive(c);
    }
    else pid=(Pid)first.Items[1];
    Equal(Tuple(A("ready"),pid),first,"ready");
    Term links=((TupleTerm)await Call(c,"process_info",pid,A("links"))).Items[1];
    bool link=links.Equals(List(c.Self));
    Check(link||links is Nil,"links");
    Equal(Tuple(A("monitored_by"),Nil.Value),await Call(c,"process_info",pid,A("monitored_by")),"monitor");
    Equal(Tuple(A("priority_messages"),A("false")),await Call(c,"process_info",c.Self,A("priority_messages")),"priority");
    var watch=await Call(c,"monitor",A("process"),pid);
    runtime.Send(pid,A("stop"));
    var down=Tuple(A("DOWN"),watch,A("process"),pid,A("normal"));
    var exit=Tuple(A("EXIT"),pid,A("normal"));
    var signal=await Receive(c);
    if(!link)Equal(down,signal,"DOWN");
    else
    {
        var other=await Receive(c);
        Check(signal.Equals(down)&&other.Equals(exit)||signal.Equals(exit)&&other.Equals(down),"EXIT and DOWN");
    }
    Equal(Tuple(A("messages"),Nil.Value),await Call(c,"process_info",c.Self,A("messages")),"empty");
    Term late=await Call(c,"spawn_request_abandon",reference);
    return Tuple(early,second,removed,again,alias,reply,order,A(link?"true":"false"),late);
}
var expected=ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")));
var rows=new List<Term>();
Exception? failed=null;
var actor=runtime.Spawn(async c=>
{
    try
    {
        await Call(c,"process_flag",A("trap_exit"),A("true"));
        foreach(TupleTerm row in Cons.Items(expected))
        {
            var request=(TupleTerm)row.Items[0];
            var outcome=await Run(c,request);
            rows.Add(Tuple(request,outcome));
            Equal(row.Items[1],outcome,request.ToString());
        }
    }
    catch(Exception error){failed=error;}
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(60)),"controller");
File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(Cons.From(rows)));
if(failed!=null)throw failed;
if(strict)runtime.AssertManagedOnly();
Check(rows.Count==60,"rows");
Console.WriteLine($"ok {mode} local={rows.Count}");
