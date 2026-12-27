using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string mode=args[0],data=Path.GetFullPath(args[1]);
const string module="dynamic_minimum";
bool beam=mode=="beam",strict=mode=="strict";
var timeout=TimeSpan.FromSeconds(15);
int steps=0,errors=0,mismatch=0,peaks=0;
void Check(bool ok,string message)
{
    if(!ok)throw new InvalidOperationException(mode+" "+message);
}
void Equal(Term expected,Term actual,string label)=>Check(expected.Equals(actual),$"{label}: expected {expected}, got {actual}");
var expected=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")));
var startup=new RuntimeLibraryStartupOptions();
if(strict)
{
    var property=typeof(RuntimeLibraryStartupOptions).GetProperty("ManagedOnly");
    Check(property!=null,"strict policy unavailable");
    property!.SetValue(startup,true);
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(r=>r.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)),"embedded resources");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"interpreter present");
    foreach(string path in new[]{data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"original image present");
}
else Check(beam||mode=="managed","mode");
byte[] image=beam?File.ReadAllBytes(Path.Combine(data,module+".beam")):[];
var selection=new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("binary"),
    beam?RuntimeModuleSelection.BeamWithRegistryImports(module,image,["binary"]):RuntimeModuleSelection.Managed("erlang")]);
await using var runtime=await ProcessRuntime.CreateWithOptionsAsync(selection,startup,CancellationToken.None);
var provider=runtime.LibrarySelection.Modules.Single(m=>m.Module!="binary");
Check(runtime.LibrarySelection.Modules.Single(m=>m.Module=="binary").Backend==RuntimeModuleBackend.Managed,"binary provider");
Check(beam?provider.Module==module&&provider.Backend==RuntimeModuleBackend.Beam&&
    string.Equals(provider.InputSha256,Convert.ToHexString(SHA256.HashData(image)),StringComparison.OrdinalIgnoreCase)
    :provider is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null},"source");
Console.Error.WriteLine($"{provider.Module} {provider.Backend} {provider.InputSha256} {string.Join(" ",provider.ManagedAssemblies)}");

ValueTask<Term> Call(ProcessContext c,string f,params Term[] args)=>runtime.Modules.Call(c,"erlang",f,args);
async ValueTask<Term> Receive(ProcessContext c)=>await c.ReceiveAsync<Term>(x=>x,timeout)??throw new TimeoutException();
Term Value(Term pairs,string key)=>Cons.Items(pairs).Cast<TupleTerm>().Single(pair=>pair.Items[0].Equals(A(key))).Items[1];
if(!beam) runtime.Modules.Register(module,"worker",1,async (c,args)=>
{
    var parent=(Pid)args[0];
    runtime.Send(parent,A("ready"));
    while(true)
    {
        Term cmd=await Receive(c),reply;
        switch(cmd)
        {
            case Atom{Name:"stop"}: return A("ok");
            case TupleTerm{Items:[Atom{Name:"change"},var key,var requested]}:
                try {reply=Tuple(A("ok"),await Call(c,"process_flag",key,requested));}
                catch(ErlangException error) when(error.ExceptionClass=="error"){reply=Tuple(A("error"),error.Reason);}
                break;
            case TupleTerm{Items:[Atom{Name:"retain"},var binary]}:
                await Call(c,"put",A("payload"),Tuple(A("tag"),binary));
                reply=A("ok");
                break;
            case Atom{Name:"retain_local"}:
                var copy=await runtime.Modules.Call(c,"binary","copy",new BitString([37]),I(4096));
                await Call(c,"put",A("payload"),Tuple(A("tag"),copy));
                reply=A("ok");
                break;
            case Atom{Name:"inspect"}:
                var item=(TupleTerm)await Call(c,"get",A("payload"));
                Equal(A("tag"),item.Items[0],"retained tuple");
                reply=await Call(c,"byte_size",item.Items[1]);
                break;
            case Atom{Name:"release"}:
                await Call(c,"erase",A("payload"));
                reply=A("ok");
                break;
            case Atom{Name:"major"}: reply=await Call(c,"garbage_collect"); break;
            case Atom{Name:"minor"}: reply=await Call(c,"garbage_collect",c.Self,List(Tuple(A("type"),A("minor")))); break;
            default:throw new InvalidOperationException($"unknown {cmd}");
        }
        runtime.Send(parent,Tuple(A("reply"),reply));
    }
});
var observed=new List<Term>();
Exception? failure=null;
var owner=runtime.Spawn(async c=>
{
  try
  {
    async Task<(Pid Pid,Term Reference)> Start(params Term[] options)
    {
        var launched=(TupleTerm)await Call(c,"spawn_opt",A(module),A("worker"),List(c.Self),List([A("monitor"),..options]));
        Term message=await Receive(c);
        Equal(A("ready"),message,"worker start");
        return ((Pid)launched.Items[0],launched.Items[1]);
    }
    async Task<Term> Ask(Pid pid,Term cmd)
    {
        if(cmd is Atom{Name:"start"})return A("ready");
        if(cmd is TupleTerm{Items:[Atom{Name:"default"},var key,var value]})return await Call(c,"system_flag",key,value);
        runtime.Send(pid,cmd is Atom{Name:"retain"}?Tuple(A("retain"),new BitString(Enumerable.Repeat((byte)37,4096).ToArray())):cmd);
        Term received=await Receive(c);
        if(received is TupleTerm{Items:[Atom{Name:"reply"},var answer]})return answer;
        throw new InvalidOperationException($"{cmd} produced unexpected {received}");
    }
    async Task<Term> Snapshot(Pid pid)
    {
        for(int attempt=0;;attempt++)
        {
            var current=await Call(c,"process_info",pid,A("status"));
            if(current is TupleTerm{Items:[_,Atom{Name:"waiting"}]})break;
            Check(attempt<5000 && current is TupleTerm,$"worker state {current}");
            await Task.Yield();
        }
        var keys=List(A("min_heap_size"),A("min_bin_vheap_size"),A("heap_size"),A("garbage_collection"),A("garbage_collection_info"));
        var fields=await Call(c,"process_info",pid,keys);
        Term h=Value(fields,"min_heap_size"), b=Value(fields,"min_bin_vheap_size"),size=Value(fields,"heap_size");
        Term policy=Value(fields,"garbage_collection"),gc=Value(fields,"garbage_collection_info");
        Equal(h,Value(policy,"min_heap_size"),"heap policy");
        Equal(b,Value(policy,"min_bin_vheap_size"),"binary policy");
        Equal(size,Value(gc,"heap_block_size"),"physical heap");
        return Tuple(h,b,size,Value(gc,"bin_vheap_block_size"),Value(gc,"bin_old_vheap_block_size"),
            Value(gc,"bin_vheap_size"),Value(gc,"bin_old_vheap_size"),Value(gc,"old_heap_size"));
    }
    async Task Stop(Pid pid,Term reference)
    {
        runtime.Send(pid,A("stop"));
        Equal(Tuple(A("DOWN"),reference,A("process"),pid,A("normal")),await Receive(c),"worker stop");
    }
    for(int i=0;i<3;i++)
    {
        var rows=new List<Term>();
        var (pid,reference)=i==1?await Start(Tuple(A("min_heap_size"),I(2000)),Tuple(A("min_bin_vheap_size"),I(200000))):await Start();
        foreach(var row in Cons.Items(expected.Items[i]).Cast<TupleTerm>())
        {
            Term cmd=row.Items[0],response=await Ask(pid,cmd);
            var snapshot=await Snapshot(pid);
            var actual=Tuple(cmd,response,snapshot);
            rows.Add(actual);
            if(!row.Equals(actual))
            {
                mismatch++;
                Console.Error.WriteLine($"step {steps} expected {row} got {actual}");
            }
            steps++;
        }
        await Stop(pid,reference);
        observed.Add(Cons.From(rows));
    }
    var failures=new List<Term>();
    foreach(var row in Cons.Items(expected.Items[3]).Cast<TupleTerm>())
    {
        Term result;
        try {result=await Call(c,"process_flag",row.Items[0],row.Items[1]);}
        catch(ErlangException guest)
        {
            result=Tuple(A(guest.ExceptionClass),guest.Reason,guest.StackTraceTerm);
            errors++;
        }
        var actual=Tuple(row.Items[0],row.Items[1],result);
        failures.Add(actual);
        if(!row.Equals(actual))
        {
            mismatch++;
            Console.Error.WriteLine($"error {errors} expected {row}, got {actual}");
        }
    }
    observed.Add(Cons.From(failures));
    var limits=new List<Term>();
    foreach(var row in Cons.Items(expected.Items[4]).Cast<TupleTerm>())
    {
        var options=new MapTerm([new(A("size"),row.Items[0]),new(A("kill"),A("true")),new(A("error_logger"),A("false"))]);
        var (pid,reference)=await Start(Tuple(A("max_heap_size"),options));
        Equal(Tuple(A("ok"),I(233)),await Ask(pid,Tuple(A("change"),A("min_heap_size"),I(4000))),"pre-limit");
        runtime.Send(pid,A("major"));
        Term msg=await Receive(c),reason;
        if(msg is TupleTerm{Items:[Atom{Name:"reply"},Atom{Name:"true"}]})
        {
            await Stop(pid,reference);
            reason=A("normal");
        }
        else
        {
            Equal(Tuple(A("DOWN"),reference,A("process"),pid,A("killed")),msg,"heap kill");
            reason=A("killed");
        }
        var actual=Tuple(row.Items[0],reason);
        limits.Add(actual);
        if(!row.Equals(actual))
        {
            mismatch++;
            Console.Error.WriteLine($"peak {peaks} expected {row}, got {actual}");
        }
        peaks++;
    }
    observed.Add(Cons.From(limits));
  }
  catch(Exception e){failure=e;}
  return Nil.Value;
});
Equal(A("normal"),await owner.Completion.WaitAsync(TimeSpan.FromSeconds(90)),"controller");
if(failure!=null)
{
    if(failure is ErlangException guest)Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    throw new InvalidOperationException(mode,failure);
}
var recorded=Tuple(observed.ToArray());
File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(recorded));
Check(steps==71&&errors==12&&peaks==2&&mismatch==0&&expected.Equals(recorded),
    $"steps={steps} errors={errors} peaks={peaks} mismatches={mismatch}");
Console.WriteLine($"ok {mode} steps={steps} errors={errors} peaks={peaks}");
