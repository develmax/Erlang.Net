using System.Reflection;
using Erlang;

const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
object Get(object o,string name) => o.GetType().GetProperty(name,flags)!.GetValue(o)!;
object Backing(BitString b) => Get(b,"NativeResourceIdentity524") ?? throw new Exception("Missing native backing");
object Call(object o,string name,params object[] args) => o.GetType().GetMethod(name,flags)!.Invoke(o,args)!;
void Check(bool value,string message)
{
    if (!value) throw new Exception(message);
}
var timeout = TimeSpan.FromSeconds(60);
int workers = int.Parse(args[0]);
int depth = int.Parse(args[1]);
Check(workers>=2 && workers%2==0 && depth>0,"Expected even worker count and positive depth");
await using var runtime = new ProcessRuntime(4);
foreach (var mode in new[]{"on_heap","off_heap"})
{
    var tracked = new List<WeakReference>();
    Exception? failure = null;
    Task? retired = null;
    var parent = runtime.Spawn(async owner =>
    {
        try
        {
            var bytes = Enumerable.Range(0,65536).Select(x=>(byte)(x%251)).ToArray();
            using var roots = (IDisposable)Call(Get(owner,"TermHeap506"),"Enter");
            int slot = (int)Call(roots,"Reserve");
            Call(roots,"Set",slot,new BitString(bytes));
            var binary = (BitString)Call(roots,"Read",slot);
            var backing = Backing(binary);
            long Refs() => (long)Get(Call(backing,"ReadBinaryInfo822",Get(backing,"BinaryPointer")),"References");
            long initial = Refs();
            retired = (Task)Get(backing,"Retired");
            tracked.Add(new(backing));
            var victims = new List<ProcessHandle>();
            var pending = new Dictionary<ReferenceTerm,Pid>();
            var ready = new List<Task>();
            for (int i=0;i<workers;i++)
            {
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var full = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var child = runtime.Spawn(async c =>
                {
                    try
                    {
                        c.TrapExits = true;
                        await runtime.Modules.Call(c,"erlang","process_flag",Term.A("message_queue_data"),Term.A(mode));
                        tracked.Add(new(c));
                        tracked.Add(new(c.Mailbox));
                        tracked.Add(new(Get(c,"TermHeap506")));
                        started.SetResult();
                        int observed = 0;
                        var marker = await c.ReceiveAsync<Term>(t =>
                        {
                            if (t is TupleTerm pair && pair.Items[1] is BitString b)
                            {
                                Check(b.Equals(binary),"Corrupt queued binary");
                                observed++;
                            }
                            return t.Equals(Term.A("check")) ? t : null;
                        },timeout);
                        Check(marker!=null && observed>=depth && c.Mailbox.Count==depth,"Incomplete queue");
                        await runtime.Modules.Call(c,"erlang","garbage_collect");
                        Check(c.Mailbox.Count==depth,"GC dropped messages");
                        full.SetResult();
                        await c.ReceiveAsync<Term>(_=>null,timeout);
                        throw new Exception("Kill did not interrupt receive");
                    }
                    catch(Exception e)
                    {
                        started.TrySetException(e);
                        full.TrySetException(e);
                        throw;
                    }
                });
                await started.Task.WaitAsync(timeout);
                victims.Add(child);
                ready.Add(full.Task);
                for (int j=0;j<2;j++) pending.Add(runtime.Monitor(owner,child.Pid),child.Pid);
                for (int j=0;j<depth;j++) runtime.Send(child.Pid,Term.Tuple(Term.I(j),binary));
                runtime.Send(child.Pid,Term.A("check"));
            }
            await Task.WhenAll(ready).WaitAsync(timeout);
            long queued = Refs();
            Console.WriteLine($"{mode} initial={initial} queued={queued}");
            Check(initial==1 && queued>=initial+workers*depth,"Insufficient shared references");
            foreach (var group in victims.Chunk(workers/2))
            {
                foreach (var child in group) runtime.Exit(owner,child.Pid,Term.A("kill"));
                var results = await Task.WhenAll(group.Select(x=>x.Completion)).WaitAsync(timeout);
                Check(results.All(x=>x.Equals(Term.A("killed"))),"Bad exit reason");
                if (group[0]==victims[0])
                {
                    long midway = Refs();
                    Console.WriteLine($"midway={midway}");
                    Check(midway>initial && midway<queued && binary.ToArray().SequenceEqual(bytes),"Bad partial release");
                }
            }
            while (pending.Count!=0)
            {
                var down = await owner.ReceiveAsync<Term>(t=>t,timeout) as TupleTerm;
                Check(down is { Items.Count:5 } && down.Items[0].Equals(Term.A("DOWN")) &&
                    down.Items[2].Equals(Term.A("process")) && down.Items[4].Equals(Term.A("killed")) &&
                    pending.Remove((ReferenceTerm)down.Items[1],out var pid) && down.Items[3].Equals(pid),"Bad DOWN");
                Check(!runtime.Demonitor(owner,(ReferenceTerm)down!.Items[1],info:true),"Stale monitor");
            }
            var timeoutAt = System.Diagnostics.Stopwatch.StartNew();
            while (Refs()!=initial && timeoutAt.Elapsed<timeout) await Task.Delay(10);
            Console.WriteLine($"after={Refs()}");
            Check(Refs()==initial && !retired.IsCompleted,"Shared references retained or owner lost");
            Check(owner.Mailbox.Count==0 && binary.ToArray().SequenceEqual(bytes),"Bad survivor");
            return Term.A("ok");
        }
        catch(Exception e) { failure=e; return Term.A("failed"); }
    });
    var status = await parent.Completion.WaitAsync(TimeSpan.FromSeconds(120));
    if (failure!=null) { Console.Error.WriteLine(failure); Environment.ExitCode=1; return; }
    Check(status.Equals(Term.A("normal")),"Observer exit");
    await retired!.WaitAsync(timeout);
    await Task.Delay(100);
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    Check(tracked.Count==1+3*workers && tracked.All(x=>!x.IsAlive),"Retained objects");
    Console.WriteLine($"verified {mode} {workers} {depth} {2*workers} killed");
}
