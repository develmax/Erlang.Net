using System.Reflection;
using Erlang;

const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
var heap = typeof(ProcessRuntime).Assembly.GetType("Erlang.ProcessTermHeap", true)!;
var type = heap.GetNestedType("CollectionScratch", BindingFlags.NonPublic)!;
IDisposable Rent() => (IDisposable)type.GetMethod("Rent", flags)!.Invoke(null, [10000])!;
object Get(object lease, string property) => type.GetProperty(property, flags)!.GetValue(lease)!;
void Check(bool condition)
{
    if (!condition) throw new InvalidOperationException("Scratch isolation failed");
}


const int workers = 16;
using var barrier = new Barrier(workers+1);
void Sync()
{
    if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30))) throw new TimeoutException();
}
var spare = type.GetField("spare", flags)!;
void Populate(bool oversized)
{
    using var scratch = Rent();
    var moves = Get(scratch,"Moves");
    moves.GetType().GetProperty("Capacity")!.SetValue(moves,10000);
    if (oversized) ((HashSet<long>)Get(scratch,"Marked")).EnsureCapacity(50000);
}
void Worker()
{
    Sync();
    Sync();
    Populate(false);
    Check(spare.GetValue(null)!=null);
    Sync();
    Sync();
    Populate(true);
    Check(spare.GetValue(null)==null);
    Sync();
    Sync();
    Populate(false);
}
var threads = Enumerable.Range(0,workers).Select(_=>new Thread(Worker)).ToArray();
foreach (var thread in threads) thread.Start();
Sync();
long baseline = GC.GetTotalMemory(true);
Sync();
Sync();
long cached = GC.GetTotalMemory(true);
Sync();
Sync();
long dropped = GC.GetTotalMemory(true);
Sync();
foreach (var thread in threads) thread.Join();
long joined = GC.GetTotalMemory(true);
Console.WriteLine("threads baseline cached dropped joined estimated_per_thread");
Console.WriteLine($"{workers} {baseline} {cached} {dropped} {joined} {(cached-dropped)/workers}");
