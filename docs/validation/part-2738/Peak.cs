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
        if (args[0].StartsWith("minor",StringComparison.Ordinal))
        {
            // Two nearly full slabs, only the second is movable. Establish
            // the promotion high-water mark without copying either slab.
            TupleTerm Wide(int key) => (TupleTerm)Call(roots,"CreateTupleInto507",Slot(),
                Enumerable.Repeat<Term>(Term.I(key),200).ToArray());
            var first = Wide(17);
            var second = Wide(23);
            var fixedBlock = Block(first);
            var movable = Block(second);
            lock (Get(heap,"Gate")) Call(heap,"CaptureRawAddress571",fixedBlock,0,1);
            var stable = Address(fixedBlock);
            var original = Buffer(movable);
            Check((long)Get(heap,"CapacityWords")==466,"Minor source capacity");
            Call(heap,"CollectBudgeted",true,(ushort)65535,0UL,466UL);
            bool fits = args[0]=="minor-exact";
            ulong limit = fits ? 932UL : 931UL;
            Call(heap,"CollectBudgeted",false,(ushort)65535,233UL,limit);
            Check(Address(fixedBlock)==stable,"Pinned promotion source moved");
            Check((bool)Get(original,"Disposed526")==fits,"Promotion budget mismatch");
            Check((long)Get(heap,"CapacityWords")== (fits ? 699 : 466),"Promotion accounting");
            Check(first.Items.All(x=>x.Equals(Term.I(17))) && second.Items.All(x=>x.Equals(Term.I(23))),
                "Promotion payload");
            Console.WriteLine($"{args[0]} {limit} {(fits ? "promoted" : "in-place")}");
            return ValueTask.FromResult<Term>(Term.A("ok"));
        }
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
        Sweep(words);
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
            Check(destinations.Count <= slabs.Count-pinned.Count,"Unexpected destination");
            if (args[0]!="pinned")
                Check(destinations.Count * 10 <= (slabs.Count-pinned.Count)*6,"Insufficient consolidation");
            foreach (object slab in destinations.Values)
                staged += (int)Get(Get(slab,"Cells"),"Length");
            Check(staged<=words,"Native staging bound exceeded");
        }
        long expected = args[0] switch { "free" => 429, "mixed" => 322, _ => 0 };
        Check(staged==233*expected,"Incorrect staging size");
        long exact = words+staged;
        Sweep(exact-1);
        Check(live.All(x=>Address(x.Block)==x.Address),"One word short moved survivors");
        Check((long)Get(heap,"CapacityWords")==words,"Partial commit");
        Sweep(exact);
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
        long after = (long)Get(heap,"CapacityWords");
        Check(after==staged+233L*pinned.Count,"Capacity accounting");
        Check(live.Select(x=>Get(x.Block,"Slab")).Distinct().Count()*233L==after,"Unused destination");
        var pair = (TupleTerm)Call(roots,"CreateTupleInto507",Slot(),new Term[]{live[0].Tuple,live[0].Tuple});
        Sweep(long.MaxValue);
        Check(ReferenceEquals(pair.Items[0],pair.Items[1]) && ReferenceEquals(pair.Items[0],live[0].Tuple),"Lost alias");
        foreach (int slot in garbage) Call(roots,"Set",slot,Term.Tuple(Term.I(slot),Term.I(1)));
        Sweep(long.MaxValue);
        Check(live.All(x=>x.Tuple.Items[0].Equals(Term.I(x.Value))),"Post-compaction allocation");
        if (args[0]=="free")
        {
            // Exercise old-to-young merging while removing young slabs.
            Call(heap,"CollectWithPromotion",false,(ushort)65535,376UL);
            foreach (int index in garbage) Call(roots,"Clear",index);
            Sweep(long.MaxValue);
            Call(heap,"SetPromotionSpace",0UL);
            Check(pair.Items.All(x=>ReferenceEquals(x,live[0].Tuple)),"Lost promoted alias");
            roots.Dispose();
            Sweep(0);
            Check((long)Get(heap,"CapacityWords")==233,"Empty heap did not return to its floor");
            using var fresh = (IDisposable)Call(heap,"Enter");
            int slot = (int)Call(fresh,"Reserve");
            Call(fresh,"Set",slot,Term.Tuple(Term.I(73)));
            var random = new Random(2737);
            var retained = new List<(TupleTerm Tuple,int Size,int Key)>();
            for (int i=1;i<=512;i++)
            {
                int width = i%11==0 ? random.Next(234,900) : random.Next(1,110);
                int index = (int)Call(fresh,"Reserve");
                var items = Enumerable.Repeat<Term>(Term.I(i),width).ToArray();
                var value = (TupleTerm)Call(fresh,"CreateTupleInto507",index,items);
                if (i%3==0) retained.Add((value,width,i));
                else Call(fresh,"Clear",index);
            }
            long fragmented = (long)Get(heap,"CapacityWords");
            Sweep(long.MaxValue);
            Check((long)Get(heap,"CapacityWords")<fragmented,"Mixed sizes failed to compact");
            foreach (var entry in retained)
                Check(entry.Tuple.Items.Count==entry.Size && entry.Tuple.Items.All(x=>x.Equals(Term.I(entry.Key))),"Mixed-size corruption");
            Sweep(long.MaxValue);
            Check(((Term)Call(fresh,"Read",slot)).Equals(Term.Tuple(Term.I(73))),"Reuse after empty sweep");
        }
        Console.WriteLine($"{args[0]} {exact} {slabs.Count} {holes} {pinned.Count} {words*IntPtr.Size} {staged*IntPtr.Size} {after*IntPtr.Size} {before} {peak}");
    }
    catch(Exception e) { failure=e; }
    return ValueTask.FromResult<Term>(Term.A("ok"));
});
var result=await worker.Completion.WaitAsync(TimeSpan.FromSeconds(100));
if (failure!=null) throw failure;
Check(result.Equals(Term.A("normal")),"Actor exit");
