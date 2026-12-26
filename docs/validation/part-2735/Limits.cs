using Erlang;
using Erlang.Otp;
using System.Reflection;
using System.Numerics;

const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
object Get(object o, string name) => o.GetType().GetProperty(name, flags)!.GetValue(o)!;
object Call(object o, string name, params object[] args) =>
    o.GetType().GetMethod(name, flags)!.Invoke(o, args)!;
object Block(Term t) => Get(t, "OwnedStorage506");
object Buffer(object b) => Get(Get(b,"Slab"),"Cells");

void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
}

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
runtime.Modules.Register("probe","check",1,async (context,args) =>
{
    var child = (ProcessContext)context;
    int limit = (int)((Integer)args[0]).Value;
    bool minor = limit >= 605;
    var heap = Get(child,"TermHeap506");
    using var frame = (IDisposable)Call(heap,"Enter");
    int listSlot = (int)Call(frame,"Reserve");
    int slot = (int)Call(frame,"Reserve");
    var expected = Cons.From(Enumerable.Range(1,minor ? 67 : 10).Select(i=>(Term)Term.I(i)));
    Call(frame,"Set",listSlot,expected);
    var list = (Term)Call(frame,"Read",listSlot);
    var pair = (TupleTerm)Call(frame,"CreateTupleInto507",slot,new Term[]{list,list});
    Call(frame,"Clear",listSlot);
    if (minor)
    {
        // Match the dictionary pair of the external OTP worker.
        Call(frame,"CreateTupleInto507",listSlot,new Term[]{Term.A("hold"),pair});
        Call(frame,"Clear",slot);
    }
    var original = Buffer(Block(pair));
    Check((long)Get(heap,"CapacityWords")==233,"Unexpected initial heap");
    await runtime.Modules.Call(child,"erlang","garbage_collect");
    Check((bool)Get(original,"Disposed526") == (limit>=466),"Copy budget was ignored");
    if (minor)
    {
        var young = Buffer(Block(pair));
        await runtime.Modules.Call(child,"erlang","garbage_collect",child.Self,
            Term.List(Term.Tuple(Term.A("type"),Term.A("minor"))));
        Check((bool)Get(young,"Disposed526") == (limit>=699),"Unexpected promotion copy");
    }
    Check(ReferenceEquals(pair.Items[0],pair.Items[1]) && expected.Equals(pair.Items[0]),"Lost shared list");
    return Term.A("ok");
});
var observer = runtime.Spawn(async c =>
{
    foreach(int limit in new[]{465,466,467,477,478,605,606,607,698,699})
    foreach(string kill in new[]{"true","false"})
    {
        var policy = new MapTerm(new Dictionary<Term,Term>
        {
            [Term.A("size")]=Term.I(limit), [Term.A("kill")]=Term.A(kill), [Term.A("error_logger")]=Term.A("false")
        });
        var options = Term.List(Term.A("monitor"),Term.Tuple(Term.A("max_heap_size"),policy));
        var pair = (TupleTerm)await runtime.Modules.Call(c,"erlang","spawn_opt",Term.A("probe"),
            Term.A("check"),Term.List(Term.I(limit)),options);
        var down = await c.ReceiveAsync(t=>t is TupleTerm { Items.Count:5 } msg &&
            msg.Items[0].Equals(Term.A("DOWN")) && msg.Items[1].Equals(pair.Items[1]) &&
            msg.Items[3].Equals(pair.Items[0]) ? msg : null,TimeSpan.FromSeconds(5)) ?? throw new TimeoutException();
        if(limit>=605) Console.Write("minor ");
        Console.WriteLine($"{limit} {kill} {down.Items[4]}");
    }
    return Term.A("ok");
});
Check((await observer.Completion.WaitAsync(TimeSpan.FromSeconds(30))).Equals(Term.A("normal")),"Observer failed");
