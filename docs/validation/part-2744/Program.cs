using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang;

const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
var deadline = TimeSpan.FromSeconds(60);
var rounds = int.Parse(args[0]);
var depth = int.Parse(args[1]);
await using var runtime = new ProcessRuntime(4);

foreach (var mode in new[] { "on_heap", "off_heap" })
{
    int delivered = 0;
    Exception? failure = null;
    var observer = runtime.Spawn(async owner =>
    {
        try
        {
            for (int i = 0; i < rounds; i++)
            {
                int phase = i % 3;
                int minimum = phase == 2 ? depth + depth / 2 : depth;
                int maximum = phase == 0 ? depth : 2 * depth;
                var start = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);
                var armed = Gate();
                var cut = Gate();
                var drained = Gate();
                var bytes = Enumerable.Range(0, 4096).Select(x => (byte)((x + i) % 251)).ToArray();
                Task? retired = null;
                var sender = runtime.Spawn(async c =>
                {
                    var target = await start.Task.WaitAsync(deadline);
                    using var roots = (IDisposable)Call(Get(c, "TermHeap506"), "Enter");
                    int slot = (int)Call(roots, "Reserve");
                    Call(roots, "Set", slot, new BitString(bytes));
                    var binary = (BitString)Call(roots, "Read", slot);
                    var backing = Get(binary, "NativeResourceIdentity524");
                    retired = (Task)Get(backing, "Retired");
                    void Send(int index) => ErlangOperatorValues.Send(c, target, Term.Tuple(Term.I(index), binary));

                    for (int j = 0; j < depth; j++)
                    {
                        Send(j);
                    }
                    ErlangOperatorValues.Send(c, target, Term.A("mark"));
                    await armed.Task.WaitAsync(deadline);
                    var info = Call(backing, "ReadBinaryInfo822", Get(backing, "BinaryPointer"));
                    Check((long)Get(info, "References") > 1, "Prefix lost shared backing");
                    for (int j = depth; j < minimum; j++)
                    {
                        Send(j);
                    }
                    cut.SetResult();
                    for (int j = minimum; j < maximum; j++)
                    {
                        Send(j);
                    }
                    await c.ReceiveAsync<Term>(t => t, deadline);
                    throw new InvalidOperationException("Sender escaped kill");
                });
                var sr = runtime.Monitor(owner, sender.Pid);
                var receiver = runtime.Spawn(async c =>
                {
                    await runtime.Modules.Call(
                        c,
                        "erlang",
                        "process_flag",
                        Term.A("message_queue_data"),
                        Term.A(mode)
                    );
                    var watch = runtime.Monitor(c, sender.Pid);
                    start.SetResult(c.Self);
                    var marker = await c.ReceiveAsync<Term>(t => t.Equals(Term.A("mark")) ? t : null, deadline);
                    Check(marker != null && c.Mailbox.Count == depth, "Missing prefix");
                    await runtime.Modules.Call(c, "erlang", "garbage_collect");
                    armed.SetResult();
                    await Down(c, watch, sender.Pid, "killed");
                    int count = c.Mailbox.Count;
                    Check(count >= minimum && count <= maximum, $"Unexpected count {count}");
                    Check(!retired!.IsCompleted, "Backing retired before drain");
                    await runtime.Modules.Call(c, "erlang", "garbage_collect");
                    for (int j = 0; j < count; j++)
                    {
                        var message = await c.ReceiveAsync<Term>(t => t, deadline) as TupleTerm;
                        Check(message is { Items.Count: 2 } && message.Items[0].Equals(Term.I(j)) &&
                            message.Items[1] is BitString b && b.ToArray().SequenceEqual(bytes), "Corrupt payload or order");
                    }
                    await sender.Completion.WaitAsync(deadline);
                    Check(c.Mailbox.Count == 0, $"Sender published {c.Mailbox.Count} messages after DOWN");
                    delivered += count;
                    drained.SetResult();

                    return Term.A("ok");
                });
                var rr = runtime.Monitor(owner, receiver.Pid);
                await cut.Task.WaitAsync(deadline);
                runtime.Exit(owner, sender.Pid, Term.A("kill"));
                await Down(owner, sr, sender.Pid, "killed");
                await Down(owner, rr, receiver.Pid, "normal");
                Check(drained.Task.IsCompletedSuccessfully, "Receiver did not finish");
                Check(owner.Mailbox.Count == 0, "Extra DOWN");
                await retired!.WaitAsync(deadline);
            }
        }
        catch (Exception e)
        {
            failure = e;
        }

        return Term.A("ok");
    });
    var status = await observer.Completion.WaitAsync(TimeSpan.FromSeconds(300));
    if (failure != null)
        ExceptionDispatchInfo.Capture(failure).Throw();
    Check(status.Equals(Term.A("normal")), "Observer exit");
    Console.WriteLine($"verified {mode} {rounds} {depth} {rounds * 3} {delivered}");
}

async Task Down(ProcessContext context, ReferenceTerm reference, Pid pid, string reason)
{
    var msg = await context.ReceiveAsync<Term>(t => t is TupleTerm { Items.Count: 5 } tuple &&
        tuple.Items[1].Equals(reference) ? t : null, deadline);
    Check(Term.Tuple(Term.A("DOWN"), reference, Term.A("process"), pid, Term.A(reason)).Equals(msg),
        $"Expected {reason}, got {msg}");
    Check(!runtime.Demonitor(context, reference, info: true), "Monitor active after DOWN");
}

static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

static void Check(bool value, string message)
{
    if (!value)
    {
        Console.Error.WriteLine(message);
        throw new InvalidOperationException(message);
    }
}

static object Get(object owner, string name) => owner.GetType().GetProperty(name, Members)!.GetValue(owner)!;

static object Call(object owner, string name, params object[] args)
    => owner.GetType().GetMethod(name, Members)!.Invoke(owner, args)!;
