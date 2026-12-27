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
foreach (var mode in new[]{"on_heap","off_heap"})
{
    Exception? failure = null;
    var observer = runtime.Spawn(async owner =>
    {
        try
        {
            for (int i=0; i<rounds; i++)
            {
                int phase = i%3;
                var ready = Gate();
                var armed = Gate();
                var begin = Gate();
                var release = Gate();
                var bytes = Enumerable.Range(0,4096).Select(x=>(byte)((x+i)%251)).ToArray();
                Task? retired = null;
                var receiver = runtime.Spawn(async c =>
                {
                    await runtime.Modules.Call(c,"erlang","process_flag",Term.A("message_queue_data"),Term.A(mode));
                    ready.SetResult();
                    var marker = await c.ReceiveAsync<Term>(t=>t.Equals(Term.A("mark")) ? t : null,timeout);
                    Check(marker!=null && c.Mailbox.Count==depth,"Incomplete prefix");
                    await runtime.Modules.Call(c,"erlang","garbage_collect");
                    armed.SetResult();
                    var drain = await c.ReceiveAsync<Term>(t=>t.Equals(Term.A("drain")) ? t : null,timeout);
                    Check(drain!=null && phase!=2,"Expected kill");
                    await runtime.Modules.Call(c,"erlang","garbage_collect");
                    for (int j=0; j<2*depth; j++)
                    {
                        var msg = await c.ReceiveAsync<Term>(t=>t,timeout) as TupleTerm;
                        Check(msg is {Items.Count:2} && msg.Items[0].Equals(Term.I(j)) &&
                            msg.Items[1] is BitString b && b.ToArray().SequenceEqual(bytes),"Corrupt payload or order");
                    }
                    Check(c.Mailbox.Count==0,"Unexpected message");
                    return Term.A("ok");
                });
                var rr = runtime.Monitor(owner,receiver.Pid);
                var sender = runtime.Spawn(async c =>
                {
                    await begin.Task.WaitAsync(timeout);
                    using var roots = (IDisposable)Call(Get(c,"TermHeap506"),"Enter");
                    int slot = (int)Call(roots,"Reserve");
                    Call(roots,"Set",slot,new BitString(bytes));
                    var binary = (BitString)Call(roots,"Read",slot);
                    var backing = Backing(binary);
                    retired = (Task)Get(backing,"Retired");
                    void Send(int j) => runtime.Send(receiver.Pid,Term.Tuple(Term.I(j),binary));
                    for (int j=0; j<depth; j++) Send(j);
                    runtime.Send(receiver.Pid,Term.A("mark"));
                    await armed.Task.WaitAsync(timeout);
                    var info = Call(backing,"ReadBinaryInfo822",Get(backing,"BinaryPointer"));
                    Check((long)Get(info,"References")>1,"No shared backing");
                    release.SetResult();
                    for (int j=depth; j<2*depth; j++) Send(j);
                    if (phase==1) runtime.Send(receiver.Pid,Term.A("drain"));
                    return Term.A("ok");
                });
                var sr = runtime.Monitor(owner,sender.Pid);
                await ready.Task.WaitAsync(timeout);
                begin.SetResult();
                await release.Task.WaitAsync(timeout);
                if (phase==2) runtime.Exit(owner,receiver.Pid,Term.A("kill"));
                async Task Down(ReferenceTerm reference, Pid pid, string reason)
                {
                    var msg = await owner.ReceiveAsync<Term>(t=>t is TupleTerm tuple &&
                        tuple.Items.Count==5 && tuple.Items[1].Equals(reference) ? t : null,timeout);
                    Check(Term.Tuple(Term.A("DOWN"),reference,Term.A("process"),pid,Term.A(reason)).Equals(msg),
                        $"Expected {reason} in phase {phase}, got {msg}");
                    Check(!runtime.Demonitor(owner,reference,info:true),"Monitor survived DOWN");
                }
                await Down(sr,sender.Pid,"normal");
                if (phase==0)
                {
                    Check(!retired!.IsCompleted,"Backing retired before drain");
                    runtime.Send(receiver.Pid,Term.A("drain"));
                }
                await Down(rr,receiver.Pid,phase==2 ? "killed" : "normal");
                Check(owner.Mailbox.Count==0,"Unexpected DOWN");
                await retired!.WaitAsync(timeout);
            }
        }
        catch (Exception e) { failure=e; }
        return Term.A("ok");
    });
    var status = await observer.Completion.WaitAsync(TimeSpan.FromSeconds(300));
    if (failure!=null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    Check(status.Equals(Term.A("normal")),"Observer exit");
    Console.WriteLine($"verified {mode} {rounds} {depth} {rounds*2}");
}
