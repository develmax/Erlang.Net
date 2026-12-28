using Erlang;
using System.Reflection;

const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
object Get(object o, string name) => o.GetType().GetProperty(name, flags)!.GetValue(o)!;
object Call(object o, string name, params object[] args) =>
    o.GetType().GetMethod(name, flags)!.Invoke(o, args)!;
object Block(Term t) => Get(t, "OwnedStorage506");
object Buffer(object b) => Get(Get(b,"Slab"),"Cells");
nint Address(object b) => (nint)Call(Buffer(b),"RawAddress571",Get(b,"AllocationOffset526"),1);
void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
}

await using var runtime = new ProcessRuntime(1);
Exception? failure = null;
var worker = runtime.Spawn(c =>
{
    try
    {
        var heap = Get(c,"TermHeap506");
        using var roots = (IDisposable)Call(heap,"Enter");
        int Slot() => (int)Call(roots,"Reserve");
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var live = new List<(TupleTerm Tuple, object Block, object Slab, nint Address, int Value)>();
        var slabs = new HashSet<object>();
        var pinned = new HashSet<object>();
        var ids = new HashSet<long>();
        var garbage = new List<int>();
        for (int i = 0; i < 6000; i++)
        {
            int slot = Slot();
            var values = Enumerable.Repeat<Term>(Term.I(i),32).ToArray();
            var tuple = (TupleTerm)Call(roots,"CreateTupleInto507",slot,values);
            if (i % 2 == 0)
            {
                garbage.Add(slot);
                continue;
            }
            var b = Block(tuple);
            var slab = Get(b,"Slab");
            if (slabs.Add(slab) && (args[0]=="pinned" || (args[0]=="mixed" && slabs.Count%4==0)))
            {
                lock (Get(heap,"Gate")) Call(heap,"CaptureRawAddress571",b,0,1);
                pinned.Add(slab);
            }
            live.Add((tuple,b,slab,Address(b),i));
            ids.Add((long)Get(b,"Identity"));
        }
        foreach (int slot in garbage) Call(roots,"Clear",slot);
        long words = (long)Get(heap,"CapacityWords");
        void Sweep(long limit) => Call(heap,"CollectBudgeted",true,(ushort)65535,0UL,(ulong)limit);
        Sweep(2*words-1);
        Check(live.All(x=>Address(x.Block)==x.Address),"Exceeded the staging limit");
        int holes = slabs.Count(x=>!(bool)Get(x,"Packed"));
        Check(holes>0,"Missing fragmentation");
        process.Refresh();
        long before = process.WorkingSet64;
        long staged = 0;
        lock (Get(heap,"Gate"))
        {
            using var plan = (IDisposable)Call(heap,"PrepareEvacuation",true,ids,0UL);
            var destinations = (System.Collections.IDictionary)plan.GetType().GetField("destinations",flags)!.GetValue(plan)!;
            Check(destinations.Count==slabs.Count-pinned.Count,"Wrong destination count");
            foreach (object slab in destinations.Values)
                staged += (int)Get(Get(slab,"Cells"),"Length");
            Check(staged<=words,"Native staging bound exceeded");
        }
        Sweep(2*words);
        process.Refresh();
        long peak = process.PeakWorkingSet64;
        foreach (var x in live)
        {
            bool fixedAddress = pinned.Contains(x.Slab);
            Check((Address(x.Block)==x.Address)==fixedAddress,"Unexpected movement");
            Check((bool)Get(Get(x.Slab,"Cells"),"Disposed526")!=fixedAddress,"Source lifetime");
            Check(fixedAddress || (bool)Get(Get(x.Block,"Slab"),"Packed"),"Unpacked destination");
            Check(x.Tuple.Items.All(v=>v.Equals(Term.I(x.Value))),"Payload changed");
        }
        Console.WriteLine($"{args[0]} {slabs.Count} {holes} {pinned.Count} {words*IntPtr.Size} {staged*IntPtr.Size} {before} {peak}");
    }
    catch(Exception e) { failure=e; }
    return ValueTask.FromResult<Term>(Term.A("ok"));
});
var result=await worker.Completion.WaitAsync(TimeSpan.FromSeconds(100));
if (failure!=null) throw failure;
Check(result.Equals(Term.A("normal")),"Actor exit");
