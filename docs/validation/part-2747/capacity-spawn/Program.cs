using System.Collections;
using System.Reflection;
using Erlang;
using static Erlang.Term;

string mode=args[0], data=Path.GetFullPath(args[1]);
bool strict=mode=="strict";
void Check(bool pass,string label){if(!pass)throw new InvalidOperationException(label);}
Check(strict||mode=="managed","mode");
if(strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(r=>r.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)),"embedded resources");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"interpreter");
    foreach(string folder in new[]{data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(folder,"*.beam",SearchOption.AllDirectories).Any(),"original image");
}
await using var runtime=new ProcessRuntime("nonode@nohost",null,3,null,Environment.ProcessorCount,
    new ProcessRuntimeOptions {ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1});
var aliases=(IDictionary)typeof(ProcessRuntime).GetField("aliases",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(runtime)!;
int executions=0;
var timeout=TimeSpan.FromSeconds(10);
var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var held=runtime.Spawn(async c=>{await release.Task; return Nil.Value;});
runtime.Modules.Register("limit_worker","run",0,(c,a)=>{Interlocked.Increment(ref executions);return ValueTask.FromResult<Term>(Nil.Value);});
var observations=new List<Term>();
Exception? failure=null;
int leaks=0;
var observer=runtime.Spawn(async c=>
{
    ValueTask<Term> Call(string name,params Term[] args)=>runtime.Modules.Call(c,"erlang",name,args);
    try
    {
        Check(runtime.ProcessLimit==3&&runtime.ProcessSnapshot().Count==3,"capacity");
        var f=await Call("make_fun",A("limit_worker"),A("run"),I(0));
        var marker=Tuple(A("sentinel"),c.Self);
        runtime.Send(c.Self,marker);
        for(int n=2;n<=5;n++)
        foreach(string path in new[]{"opt","request","badopt","bad_request","silent"})
        {
            Term opts=List(Tuple(A("monitor"),List(A("priority"),Tuple(A("alias"),A("explicit_unalias")))));
            if(path is "badopt" or "bad_request")opts=new Cons(A("bad"),opts);
            if(path=="silent")opts=new Cons(Tuple(A("reply"),A("no")),opts);
            string operation=path is "opt" or "badopt"?"spawn_opt":"spawn_request";
            Term[] a=n switch {
                2=>[f,opts],
                3=>[A(runtime.Node),f,opts],
                4=>[A("erlang"),A("apply"),List(f,Nil.Value),opts],
                _=>[A(runtime.Node),A("erlang"),A("apply"),List(f,Nil.Value),opts]};
            Term outcome;
            try
            {
                var reference=(ReferenceTerm)await Call(operation,a);
                Term payload;
                if(path=="silent")
                {
                    Check(c.Mailbox.Count==1,"silent failure");
                    payload=A("silent");
                }
                else
                {
                    var reply=(TupleTerm?)await c.ReceiveAsync<Term>(x=>x is TupleTerm{Items:[_,ReferenceTerm id,_,_]}&&id.Equals(reference)?x:null,timeout);
                    Check(reply!=null&&reply.Equals(Tuple(A("spawn_reply"),reference,A("error"),reply.Items[3])),"failure reply");
                    payload=Tuple(A("error"),reply!.Items[3]);
                }
                outcome=Tuple(A("reply"),payload,await Call("unalias",reference),await Call("spawn_request_abandon",reference));
            }
            catch(ErlangException error)
            {
                var frame=(TupleTerm)((Cons)error.StackTraceTerm).Head;
                Check(frame.Equals(Tuple(A("erlang"),A(operation),Cons.From(a),frame.Items[3])), $"frame mismatch {n} {path} {frame}");
                outcome=Tuple(A("exception"),A(error.ExceptionClass),error.Reason,frame.Items[3]);
            }
            if(aliases.Count!=leaks)
            {
                Console.Error.WriteLine($"reserved aliases after {n} {path}: {aliases.Count} (expected zero)");
                leaks=aliases.Count;
            }
            observations.Add(Tuple(I(n),A(path),outcome));
        }
        Check(marker.Equals(await c.ReceiveAsync<Term>(x=>x,timeout))&&c.Mailbox.Count==0,"sentinel");
        foreach(string field in new[]{"monitors","messages","priority_messages"})
            Check((await Call("process_info",c.Self,A(field))).Equals(Tuple(A(field),field=="priority_messages"?A("false"):Nil.Value)),field);
        Check(runtime.ProcessSnapshot().Count==3&&executions==0,"unexpected body");
    }
    catch(Exception error){failure=error;}
    return Nil.Value;
});
try
{
    Check((await observer.Completion.WaitAsync(timeout)).Equals(A("normal")),"observer");
    if(failure!=null)throw failure;
}
finally
{
    release.SetResult();
    await held.Completion.WaitAsync(timeout);
}
Check(runtime.ProcessSnapshot().Count==1,"release");
var replacement=runtime.Spawn(c=>ValueTask.FromResult<Term>(Nil.Value));
Check(!replacement.Pid.Equals(held.Pid)&&(await replacement.Completion.WaitAsync(timeout)).Equals(A("normal")),"reuse");
Term expected=ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")));
Term actual=Cons.From(observations);
File.WriteAllBytes(Path.Combine(data,mode+".etf"),ExternalTermFormat.Encode(actual));
if(strict)runtime.AssertManagedOnly();
foreach(var (e,a) in Cons.Items(expected).Zip(observations))
    if(!e.Equals(a))Console.Error.WriteLine($"expected {e}, got {a}");
Check(expected.Equals(actual)&&leaks==0&&observations.Count==20,$"rows={observations.Count} leaks={leaks}");
Console.WriteLine($"ok {mode} capacity=3 cases=20 aliases=0 sentinel=ok");
