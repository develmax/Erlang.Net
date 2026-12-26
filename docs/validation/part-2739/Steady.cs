using System.Diagnostics;
using System.Reflection;
using Erlang;

const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
object Get(object o, string name) => o.GetType().GetProperty(name, flags)!.GetValue(o)!;
object Call(object o, string name, params object[] args) => o.GetType().GetMethod(name, flags)!.Invoke(o,args)!;
await using var runtime = new ProcessRuntime(1);
bool reverse = args[0] == "reverse";
int warmups = reverse ? 300 : 50;
foreach (bool churn in new[]{reverse, !reverse})
foreach (int n in new[]{10000})
{
    Exception? error = null;
    var worker = runtime.Spawn(c =>
    {
        try
        {
            var heap = Get(c,"TermHeap506");
            using var frame = (IDisposable)Call(heap,"Enter");
            int discarded = (int)Call(frame,"Reserve");
            int slot = (int)Call(frame,"Reserve");
            var list = Cons.From(Enumerable.Range(1,n).Select(i => (Term)Term.I(i)));
            Call(frame,"Set",slot,list);
            var collect = heap.GetType().GetMethod("Collect",flags)!.CreateDelegate<Func<long>>(heap);
            for (int i=0;i<warmups;i++) collect();
            long capacity = (long)Get(heap,"CapacityWords");
            var elapsed = new double[201];
            var block = Get(Call(frame,"Read",slot),"OwnedStorage506");
            object previous = Get(block,"Slab");
            int moves = 0;
            long total = 0;
            for (int i=0;i<elapsed.Length;i++)
            {
                if (churn)
                {
                    Call(frame,"Set",discarded,Term.Tuple(Term.I(i),Term.I(i)));
                    Call(frame,"Clear",discarded);
                }
                long start = GC.GetAllocatedBytesForCurrentThread();
                long t = Stopwatch.GetTimestamp();
                long reclaimed = collect();
                elapsed[i] = Stopwatch.GetElapsedTime(t).TotalMicroseconds;
                total += GC.GetAllocatedBytesForCurrentThread() - start;
                var current = Get(block,"Slab");
                if (!ReferenceEquals(previous,current)) moves++;
                previous = current;
                if (reclaimed!=(churn ? 2 : 0)) throw new Exception("Lost live cells");
            }
            long allocated = total/elapsed.Length;
            Array.Sort(elapsed);
            if (capacity!=(long)Get(heap,"CapacityWords") ||
                !Cons.Items((Term)Call(frame,"Read",slot)).SequenceEqual(Cons.Items(list)))
                throw new Exception("Capacity or list changed");
            Console.WriteLine(FormattableString.Invariant($"{(churn ? "churn" : "live")} {n} {capacity} {elapsed[100]:F1} {allocated} {moves}"));
        }
        catch (Exception e) { error=e; }
        return ValueTask.FromResult<Term>(Term.A("ok"));
    });
    await worker.Completion.WaitAsync(TimeSpan.FromSeconds(45));
    if (error!=null) throw error;
}
