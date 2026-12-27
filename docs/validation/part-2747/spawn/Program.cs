using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="launch_policy";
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
Term Value(Term pairs,string key)=>Cons.Items(pairs).Cast<TupleTerm>().Single(pair=>pair.Items[0].Equals(A(key))).Items[1];
async ValueTask<Term> Read(ProcessContext c,Pid pid,string field)
{
    var info=(TupleTerm)await Call(c,"process_info",pid,A(field));
    Equal(A(field),info.Items[0],"field");
    return info.Items[1];
}
Atom B(bool value)=>A(value?"true":"false");
if(!beam)runtime.Modules.Register(module,"worker",0,async (c,args)=>
{
    var parent=(Pid)await Read(c,c.Self,"parent");
    var binding=await Call(c,"process_flag",A("scheduler"),I(0));
    var distribution=await Call(c,"process_flag",A("async_dist"),A("false"));
    runtime.Send(parent,Tuple(A("ready"),c.Self,binding,distribution));
    Equal(A("stop"),await Receive(c),"worker");
    return A("ok");
});

async Task<Term[]> Arguments(ProcessContext c,string label,int n,Term options)
{
    Term m=A(module),f=A("worker"),node=A(runtime.Node),empty=Nil.Value;
    if(label=="shape.tuple")return n==2?[Tuple(m,f),options]:[node,Tuple(m,f),options];
    if(label=="shape.bad-fun")return [I(42),options];
    if(label=="shape.bad-tuple")return [Tuple(I(42),f),options];
    if(n<=3)
    {
        var fun=await Call(c,"make_fun",m,f,I(0));
        if(label=="shape.invalid-node")node=I(42);
        return n==2?[fun,options]:[node,fun,options];
    }
    switch(label)
    {
        case "shape.bad-module":m=I(42);break;
        case "shape.bad-function":f=I(42);break;
        case "shape.bad-list":empty=new Cons(A("bad"),A("tail"));break;
        case "shape.arguments-atom":empty=A("bad");break;
    }
    return n==4?[m,f,empty,options]:[node,m,f,empty,options];
}

async Task<(string Key,Term Value)?> Setup(ProcessContext c,string label)
{
    Term Limit(int size)=>new MapTerm([new(A("size"),I(size)),new(A("kill"),B(false)),new(A("error_logger"),B(false)),new(A("include_shared_binaries"),B(true))]);
    async ValueTask<Term> Flag(string key,Term value)=>await Call(c,"process_flag",A(key),value);
    async ValueTask<(string,Term)> Change(string key,Term value)=>(key,await Call(c,"system_flag",A(key),value));
    switch(label)
    {
        case "defaults.parent":
            await Flag("priority",A("low"));
            await Flag("min_heap_size",I(2000));
            await Flag("min_bin_vheap_size",I(200000));
            await Flag("message_queue_data",A("off_heap"));
            await Flag("max_heap_size",Limit(0));
            await Flag("fullsweep_after",I(6));
            await Flag("async_dist",B(true));
            return null;
        case "defaults.queue":
            await Flag("message_queue_data",A("off_heap"));
            return null;
        case "defaults.heap":
        case "defaults.minimum-conflict":return await Change("min_heap_size",I(2000));
        case "defaults.binary":return await Change("min_bin_vheap_size",I(200000));
        case "defaults.max":return await Change("max_heap_size",Limit(200000));
        case "defaults.sweep":return await Change("fullsweep_after",I(17));
        case "defaults.maximum-conflict":
            return await Change("max_heap_size",new MapTerm([new(A("size"),I(3000)),new(A("error_logger"),B(false))]));
        case "defaults.max-partial":return await Change("max_heap_size",Limit(0));
        default:return null;
    }
}

async Task<Term> Protocol(ProcessContext c,string name,Term launch)
{
    Pid? pid=null;
    ReferenceTerm? reference=null;
    Term reply=A("none"),type;
    Term? first=null;
    if(name=="spawn_request")
    {
        reference=(ReferenceTerm)launch;
        type=A("request");
        first=await Receive(c);
        if(first is TupleTerm{Items:[var tag,ReferenceTerm id,Atom status,var payload]})
        {
            Equal(reference,id,"reply ref");
            if(status.Name=="error")return Tuple(A("reply"),tag,status,payload);
            Equal(A("ok"),status,"reply status");
            pid=(Pid)payload;
            first=null;
            reply=Tuple(tag,status);
        }
    }
    else if(launch is TupleTerm{Items:[Pid child,ReferenceTerm monitor]})
    {
        pid=child;reference=monitor;type=A("monitored");
    }
    else
    {
        pid=(Pid)launch;type=A("plain");
    }
    first??=await Receive(c);
    if(first is not TupleTerm{Items:[Atom{Name:"ready"},Pid sender,var scheduler,var distribution]})
        throw new InvalidOperationException($"unexpected first message {first}");
    if(pid!=null)Equal(pid,sender,"child identity");
    pid=sender;
    Term keys=Cons.From(new[]{"priority","message_queue_data","min_heap_size","min_bin_vheap_size",
        "max_heap_size","fullsweep_after","initial_call","priority_messages","heap_size",
        "garbage_collection_info","links","monitored_by"}.Select(A));
    var fields=await Call(c,"process_info",pid,keys);
    Term flags=Cons.From(Cons.Items(fields).Take(9));
    Term gc=Value(fields,"garbage_collection_info");
    var physical=Tuple(Value(gc,"heap_block_size"),Value(gc,"bin_vheap_block_size"),Value(gc,"bin_old_vheap_block_size"));
    bool Present(string key)
    {
        var list=Value(fields,key);
        if(list is Nil)return false;
        Equal(List(c.Self),list,key);
        return true;
    }
    bool linked=Present("links"),monitored=Present("monitored_by");
    var priority=await Read(c,c.Self,"priority_messages");
    var alias=monitored?await Call(c,"unalias",reference!):B(false);
    var watch=monitored?reference!:(ReferenceTerm)await Call(c,"monitor",A("process"),pid);
    runtime.Send(pid,A("stop"));
    Term? down=null;
    bool exit=false;
    for(int count=0;count<(linked?2:1);count++)
    {
        Term message=await Receive(c);
        if(message is TupleTerm{Items:[var notification,ReferenceTerm refId,Atom{Name:"process"},Pid source,Atom{Name:"normal"}]})
        {
            Equal(watch,refId,"DOWN ref");
            Equal(pid,source,"DOWN pid");
            down=notification;
        }
        else
        {
            Equal(Tuple(A("EXIT"),pid,A("normal")),message,"EXIT");
            exit=true;
        }
    }
    Check(down!=null&&linked==exit,"completion");
    Equal(Nil.Value,await Read(c,c.Self,"messages"),"mailbox");
    Equal(B(false),await Read(c,c.Self,"priority_messages"),"priority reset");
    var late=name=="spawn_request"?await Call(c,"spawn_request_abandon",reference!):B(false);
    return Tuple(A("ready"),type,reply,scheduler,distribution,flags,physical,
        Tuple(B(linked),B(monitored),priority,alias),down!,late);
}

async Task<Term> Run(ProcessContext c,TupleTerm row)
{
    await Call(c,"process_flag",A("trap_exit"),B(true));
    string label=((Atom)row.Items[0]).Name,name=((Atom)row.Items[1]).Name;
    int n=(int)((Integer)row.Items[2]).Value;
    var restore=await Setup(c,label);
    try
    {
        var args=await Arguments(c,label,n,row.Items[3]);
        Term result;
        try {result=await Call(c,name,args);}
        catch(ErlangException error)
        {
            var frames=new List<Term>();
            foreach(var frame in Cons.Items(error.StackTraceTerm).Cast<TupleTerm>())
            {
                if(frame.Items[2].Equals(Cons.From(args)))
                    frames.Add(Tuple(frame.Items[0],frame.Items[1],A("original_arguments"),frame.Items[3]));
                else frames.Add(frame);
            }
            return Tuple(A("exception"),A(error.ExceptionClass),error.Reason,Cons.From(frames));
        }
        if(label=="shape.tuple")
        {
            var handle=(TupleTerm)result;
            var down=(TupleTerm)await Receive(c);
            Equal(Tuple(A("DOWN"),handle.Items[1],A("process"),handle.Items[0],down.Items[4]),down,"tuple DOWN");
            return Tuple(A("child_exit"),down.Items[4]);
        }
        return await Protocol(c,name,result);
    }
    finally
    {
        if(restore is { } previous)await Call(c,"system_flag",A(previous.Key),previous.Value);
    }
}

var expected=Cons.Items(ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")))).Cast<TupleTerm>().ToArray();
var observations=new List<Term>();
int mismatches=0,ready=0,errors=0,replies=0,exits=0;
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
        case "reply":replies++;break;
        case "child_exit":exits++;break;
    }
    if(!answer!.Equals(expected[i].Items[1]))
    {
        mismatches++;
        Console.Error.WriteLine($"#{i} {request} expected {expected[i].Items[1]} got {answer}");
    }
}
File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(Cons.From(observations)));
if(strict)runtime.AssertManagedOnly();
Check(mismatches==0&&expected.Length==1040&&ready==668&&errors==214&&replies==156&&exits==2,
    $"rows={expected.Length} success={ready} stacks={errors} async_errors={replies} exits={exits} mismatches={mismatches}");
Console.WriteLine($"ok {mode} rows={expected.Length} success={ready} stacks={errors} async_errors={replies} exits={exits}");
