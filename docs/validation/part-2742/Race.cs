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

int rounds = int.Parse(args[0]);
int depth = int.Parse(args[1]);
TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
await using var runtime = new ProcessRuntime(4);
foreach (string mode in new[]{"on_heap","off_heap"})
{
    Exception? failure = null;
    int removed = 0, late = 0;
    Task? retired = null;
    var parent = runtime.Spawn(async owner =>
    {
        try
        {
            var bytes = Enumerable.Range(0,4096).Select(x=>(byte)(x%251)).ToArray();
            using var roots = (IDisposable)Call(Get(owner,"TermHeap506"),"Enter");
            int slot = (int)Call(roots,"Reserve");
            Call(roots,"Set",slot,new BitString(bytes));
            var binary = (BitString)Call(roots,"Read",slot);
            var backing = Backing(binary);
            long Refs() => (long)Get(Call(backing,"ReadBinaryInfo822",Get(backing,"BinaryPointer")),"References");
            retired = (Task)Get(backing,"Retired");
            long initial = Refs();
            for (int round=0;round<rounds;round++)
            {
                int phase = round%3;
                var ready = Gate();
                var go = Gate();
                var armed = Gate();
                var progress = Gate();
                var victim = runtime.Spawn(async c =>
                {
                    c.TrapExits = true;
                    await runtime.Modules.Call(c,"erlang","process_flag",Term.A("message_queue_data"),Term.A(mode));
                    ready.SetResult();
                    var start = await c.ReceiveAsync<Term>(t=>t.Equals(Term.A("start")) ? t : null,timeout);
                    Check(start!=null && c.Mailbox.Count==depth,"Missing prefix");
                    await runtime.Modules.Call(c,"erlang","garbage_collect");
                    armed.SetResult();
                    await go.Task.WaitAsync(timeout);
                    for (int i=0;i<4;i++)
                    {
                        await runtime.Modules.Call(c,"erlang","garbage_collect");
                        await Task.Yield();
                    }
                    await c.ReceiveAsync<Term>(_=>null,timeout);
                    throw new Exception("Kill timeout");
                });
                await ready.Task.WaitAsync(timeout);
                var pid = victim.Pid;
                var permanent = runtime.Monitor(owner,pid);
                var raced = runtime.Monitor(owner,pid);
                var flushed = runtime.Monitor(owner,pid);
                for (int j=0;j<depth;j++) runtime.Send(pid,Term.Tuple(Term.I(j),binary));
                runtime.Send(pid,Term.A("start"));
                await armed.Task.WaitAsync(timeout);
                Check(Refs()>initial,"Prefix did not retain shared storage");
                var killer = runtime.Spawn(async k =>
                {
                    await go.Task.WaitAsync(timeout);
                    if (phase==0) await progress.Task.WaitAsync(timeout);
                    runtime.Exit(k,pid,Term.A("kill"));
                    return Term.A("ok");
                });
                go.SetResult();
                async Task WaitForDown()
                {
                    var down = Term.Tuple(Term.A("DOWN"),permanent,Term.A("process"),pid,Term.A("killed"));
                    var received = await owner.ReceiveAsync<Term>(t=>t.Equals(down) ? t : null,timeout);
                    Check(received!=null,"Missing permanent DOWN");
                }
                if (phase==1) await WaitForDown();
                var dynamicRef = runtime.Monitor(owner,pid);
                for (int j=0;j<depth;j++)
                {
                    runtime.Send(pid,Term.Tuple(Term.I(depth+j),binary));
                    if (j==depth/2) progress.TrySetResult();
                }
                bool won = runtime.Demonitor(owner,raced,info:true);
                if (won) removed++;
                runtime.Demonitor(owner,flushed,flush:true,info:true);
                Check((await killer.Completion.WaitAsync(timeout)).Equals(Term.A("normal")),"Killer failed");
                Check((await victim.Completion.WaitAsync(timeout)).Equals(Term.A("killed")),"Bad victim exit");
                if (phase!=1) await WaitForDown();
                var post = runtime.Monitor(owner,pid);
                var expected = new HashSet<ReferenceTerm>{dynamicRef,post};
                if (!won) expected.Add(raced);
                while (expected.Count>0)
                {
                    var msg = await owner.ReceiveAsync<Term>(t=>t,timeout) as TupleTerm;
                    Check(msg is {Items.Count:5} && msg.Items[0].Equals(Term.A("DOWN")) &&
                        msg.Items[2].Equals(Term.A("process")) && msg.Items[3].Equals(pid),"Invalid DOWN");
                    var reference = (ReferenceTerm)msg!.Items[1];
                    Check(expected.Remove(reference),"Duplicate, removed or flushed DOWN");
                    bool missing = msg.Items[4].Equals(Term.A("noproc"));
                    if (reference.Equals(dynamicRef) && missing) late++;
                    if (reference.Equals(post) || (reference.Equals(dynamicRef) && phase==1))
                        Check(missing,"Post-exit monitor missed noproc");
                    else if (!reference.Equals(dynamicRef) || phase==0 || !missing)
                        Check(msg.Items[4].Equals(Term.A("killed")),"Unexpected reason");
                    Check(!runtime.Demonitor(owner,reference,info:true),"Active completed monitor");
                }
                foreach (var reference in new[]{permanent,raced,flushed})
                    Check(!runtime.Demonitor(owner,reference,info:true),"Monitor still active");
                Check(owner.Mailbox.Count==0 && binary.ToArray().SequenceEqual(bytes),"Bad survivor or extra DOWN");
            }
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (Refs()!=initial && timer.Elapsed<timeout) await Task.Delay(10);
            Check(Refs()==initial && !retired.IsCompleted,"Backing accounting");
            return Term.A("ok");
        }
        catch (Exception e) { failure=e; return Term.A("failed"); }
    });
    var status = await parent.Completion.WaitAsync(TimeSpan.FromSeconds(180));
    if (failure!=null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    Check(status.Equals(Term.A("normal")),"Observer exit");
    await retired!.WaitAsync(timeout);
    Console.WriteLine($"verified {mode} {rounds} {depth} {removed} {late}");
}
