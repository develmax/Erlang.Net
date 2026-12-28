using System.Diagnostics;
using System.Reflection;
using Erlang;

const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
object Get(object o, string name) => o.GetType().GetProperty(name, flags)!.GetValue(o)!;
object Call(object o, string name, params object[] args) => o.GetType().GetMethod(name, flags)!.Invoke(o,args)!;
await using var runtime = new ProcessRuntime(1);
foreach (int n in new[]{100,1000,10000})
{
    Exception? error = null;
    var worker = runtime.Spawn(c =>
    {
        try
        {
            var heap = Get(c,"TermHeap506");
            using var frame = (IDisposable)Call(heap,"Enter");
            int slot = (int)Call(frame,"Reserve");
            var list = Cons.From(Enumerable.Range(1,n).Select(i => (Term)Term.I(i)));
            Call(frame,"Set",slot,list);
            var collect = heap.GetType().GetMethod("Collect",flags)!.CreateDelegate<Func<long>>(heap);
            for (int i=0;i<4;i++) collect();
            long capacity = (long)Get(heap,"CapacityWords");
            var elapsed = new double[21];
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<elapsed.Length;i++)
            {
                long t = Stopwatch.GetTimestamp();
                long reclaimed = collect();
                elapsed[i] = Stopwatch.GetElapsedTime(t).TotalMicroseconds;
                if (reclaimed!=0) throw new Exception("Lost live cells");
            }
            long allocated = (GC.GetAllocatedBytesForCurrentThread()-start)/elapsed.Length;
            Array.Sort(elapsed);
            if (capacity!=(long)Get(heap,"CapacityWords") ||
                !Cons.Items((Term)Call(frame,"Read",slot)).SequenceEqual(Cons.Items(list)))
                throw new Exception("Capacity or list changed");
            Console.WriteLine(FormattableString.Invariant($"{n} {capacity} {elapsed[10]:F1} {allocated}"));
        }
        catch (Exception e) { error=e; }
        return ValueTask.FromResult<Term>(Term.A("ok"));
    });
    await worker.Completion.WaitAsync(TimeSpan.FromSeconds(45));
    if (error!=null) throw error;
}
