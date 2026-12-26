using Erlang;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Concurrent;

const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
object Get(object o, string name) => o.GetType().GetProperty(name, flags)!.GetValue(o)!;
object Call(object o, string name, params object[] args) =>
    o.GetType().GetMethod(name, flags)!.Invoke(o,args)!;
var threads = new ConcurrentDictionary<int,byte>();
var held = new ConcurrentQueue<object>();
var samples = new ConcurrentQueue<(WeakReference Context, WeakReference Heap, WeakReference List, WeakReference Buffer)>();
var deadline = TimeSpan.FromSeconds(60);
async Task Wave(ProcessRuntime runtime, int count)
{
    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    int remaining = count;
    int initial = runtime.DebugProcesses().Length;
    var tasks = new List<Task<Term>>();
    for (int i=0; i<count; i++)
    {
        bool stop = args[0]=="mixed" && (i & 1)!=0;
        var handle = runtime.Spawn(async c =>
        {
            try
            {
                var heap = Get(c,"TermHeap506");
                using var frame = (IDisposable)Call(heap,"Enter");
                int slot = (int)Call(frame,"Reserve");
                var data = Cons.From(Enumerable.Range(1,64).Select(n => (Term)Term.I(n)));
                Call(frame,"Set",slot,data);
                var list = (Term)Call(frame,"Read",slot);
                var block = Get(list,"OwnedStorage506");
                var old = Get(Get(block,"Slab"),"Cells");
                Call(heap,"Collect");
                var cells = Get(Get(block,"Slab"),"Cells");
                if (ReferenceEquals(old,cells) || !(bool)Get(old,"Disposed526") || !list.Equals(data))
                    throw new Exception("Bad initial evacuation");
                threads.TryAdd(Environment.CurrentManagedThreadId,0);
                held.Enqueue(cells);
                samples.Enqueue((new(c),new(heap),new(list),new(cells)));
                if (Interlocked.Decrement(ref remaining)==0) ready.TrySetResult();
                await release.Task;
                if (!list.Equals(data)) throw new Exception("Lost suspended list");
                if (stop) c.Exit(Term.A("probe_stop"));
                return Term.A("ok");
            }
            catch (Exception e) { ready.TrySetException(e); throw; }
        });
        tasks.Add(handle.Completion);
    }
    try
    {
        await ready.Task.WaitAsync(deadline);
        if (runtime.DebugProcesses().Length != initial+count) throw new Exception("Missing actors");
    }
    finally { release.TrySetResult(); }
    await Task.WhenAll(tasks).WaitAsync(deadline);
    for (int i=0; i<count; i++)
    {
        string expected = args[0]=="mixed" && (i & 1)!=0 ? "probe_stop" : "normal";
        if (!tasks[i].Result.Equals(Term.A(expected))) throw new Exception("Unexpected exit");
    }
    var timer = Stopwatch.StartNew();
    while (runtime.DebugProcesses().Length!=initial || held.Any(b=>!(bool)Get(b,"Disposed526")))
    {
        if (timer.Elapsed>deadline) throw new Exception("Actor or native buffer did not retire");
        await Task.Delay(10);
    }
    if (held.Count!=count) throw new Exception("Incomplete buffer sample");
    held.Clear();
}

void Measure(int wave)
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    int contexts=0, heaps=0, lists=0, buffers=0, open=0;
    foreach (var s in samples)
    {
        if (s.Context.IsAlive) contexts++;
        if (s.Heap.IsAlive) heaps++;
        if (s.List.IsAlive) lists++;
        if (s.Buffer.Target is {} cells)
        {
            buffers++;
            if (!(bool)Get(cells,"Disposed526")) open++;
        }
    }
    int sampled = samples.Count;
    samples.Clear();
    long managed = GC.GetTotalMemory(true);
    using var process = Process.GetCurrentProcess();
    Console.WriteLine($"{wave} {sampled} {threads.Count} {contexts} {heaps} {lists} {buffers} {open} {managed} {process.WorkingSet64}");
    if (contexts+heaps+lists+buffers+open!=0) throw new Exception("Retained actor state");
}
Console.WriteLine("wave actors threads contexts heaps lists buffers open managed_bytes rss_bytes");
await using (var runtime = new ProcessRuntime(4))
{
    for (int wave=1;wave<=16;wave++)
    {
        await Wave(runtime,1024);
        await Task.Delay(100);
        Measure(wave);
    }
}
await Task.Delay(100);
Measure(0);
if (threads.Count < 2) throw new Exception("No parallel coverage");
