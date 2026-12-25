using Erlang;
using System.Reflection;
using System.Numerics;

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
        void Collect(bool major) => Call(heap,"CollectGeneration508",major,(ushort)65535);
        int garbage = Slot(), child = Slot(), parent = Slot();
        Call(roots,"Set",garbage,Term.Tuple(Term.I(1),Term.I(2)));
        var expected = Term.Tuple(new Integer(BigInteger.One << 132),new FloatTerm(3.125),Term.List(Term.I(42)));
        Call(roots,"Set",child,expected);
        var shared = (TupleTerm)Call(roots,"Read",child);
        int separate = Slot();
        Call(roots,"Set",separate,expected);
        var equal = (TupleTerm)Call(roots,"Read",separate);
        var pair = (TupleTerm)Call(roots,"CreateTupleInto507",parent,new Term[]{shared,shared,equal});
        var block = Block(shared);
        var identity = Get(block,"Identity");
        Call(roots,"Clear",garbage);
        Call(roots,"Clear",child);
        Call(roots,"Clear",separate);
        lock (Get(heap,"Gate"))
        {
            // Abandon a staged plan before publishing it. Source ownership
            // must be intact, with no duplicated or prematurely freed handles.
            var originalAddress = Address(block);
            var ids = new HashSet<long> { (long)identity };
            using ((IDisposable)Call(heap,"PrepareEvacuation",true,ids,0UL)) { }
            Check(Address(block)==originalAddress && expected.Equals(shared),"Staging modified live data");
            int original = (int)Get(block,"AllocationOffset526");
            for (int i=0;i<32;i++)
            {
                var from = Buffer(block);
                var address = Address(block);
                Collect(i%2==0);
                Check((bool)Get(from,"Disposed526"),"Old arena retained");
                Check(Address(block)!=address,"Native address unchanged");
                Check(ReferenceEquals(pair.Items[0],shared) && ReferenceEquals(pair.Items[1],shared),"Broken sharing");
                Check(ReferenceEquals(Block(shared),block) && identity.Equals(Get(block,"Identity")),"Identity changed");
                Check(expected.Equals(shared),"Scalar or list corrupted");
                Check(!ReferenceEquals(Block(equal),block) && ReferenceEquals(pair.Items[2],equal)
                    && equal.Equals(shared),"Distinct equal objects merged");
                if (i==0) Check((int)Get(block,"AllocationOffset526") < original,"Hole not compacted");
            }
            var sizes = typeof(ProcessRuntime).Assembly.GetType("Erlang.DebugSharingSize")!;
            ulong Size(string name) => (ulong)sizes.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Single(m => m.Name==name && m.GetParameters().Length==2).Invoke(null,new object[]{runtime,pair})!;
            void Sample() => Console.WriteLine($"{Size("Shared")} {Size("Flat")}");
            // Force a major -> promotion -> minor -> full-sweep sequence.
            Collect(true);
            Sample();
            var young = Buffer(block);
            Call(heap,"CollectWithPromotion",false,(ushort)65535,376UL);
            object? Old() => heap.GetType().GetField("promotionSpace",flags)!.GetValue(heap);
            var old = Old() ?? throw new InvalidOperationException("No promotion space");
            Check(ReferenceEquals(old,Get(block,"Slab")) && (bool)Get(young,"Disposed526"),"Promotion failed");
            Sample();
            var mature = Address(block);
            Collect(false);
            Check(mature==Address(block),"Old block moved on minor GC");
            Collect(true);
            Call(heap,"SetPromotionSpace",0UL);
            Sample();
            Check(Old()==null && (bool)Get(Get(old,"Cells"),"Disposed526"),"Old generation retained");
            Check(expected.Equals(shared) && ReferenceEquals(pair.Items[1],shared),"Lost promoted child");
            var borrowedAddress = Address(block);
            using ((IDisposable)Call(heap,"Borrow",roots,shared))
            {
                Collect(true);
                Check(Address(block)==borrowedAddress,"Borrowed tuple moved");
            }
            Collect(true);
            Check(Address(block)!=borrowedAddress,"Expired borrow pinned tuple");
            var pin = Call(heap,"CaptureRawAddress571",block,0,1);
            var stable = Address(block);
            Collect(true);
            Check(Address(block)==stable && (nint)Get(pin,"Address571")==stable,"Published address moved");
            int large = Slot();
            var children = Enumerable.Repeat<Term>(shared,1024).ToArray();
            var wide = (TupleTerm)Call(roots,"CreateTupleInto507",large,children);
            var other = Block(wide);
            var previous = Buffer(other);
            Check(!ReferenceEquals(previous,Buffer(block)),"Expected separate slabs");
            Call(roots,"Clear",parent);
            Collect(true);
            Check((bool)Get(previous,"Disposed526") && Address(block)==stable,"Mixed pin failed");
            Check(wide.Items.All(x => ReferenceEquals(x,shared)) && shared.Equals(expected),"Cross-slab aliases lost");
            Call(roots,"Clear",large);
            Collect(true);
            try { _=shared.Items[0]; throw new InvalidOperationException("Dead view readable"); }
            catch (ObjectDisposedException) { }
        }
    }
    catch(Exception e) { failure=e; }
    return ValueTask.FromResult<Term>(Term.A("ok"));
});
var result=await worker.Completion.WaitAsync(TimeSpan.FromSeconds(30));
if (failure!=null) throw failure;
Check(result.Equals(Term.A("normal")),"Actor exit");
Console.WriteLine("32 moves, promotion, old-space retirement, scoped borrow, shared child, packed hole, released buffers, pinned header, 1024 cross-slab aliases and stale view passed");
