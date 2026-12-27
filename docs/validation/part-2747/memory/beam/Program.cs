using Erlang;
using static Erlang.Term;
using System.Runtime.ExceptionServices;

var timeout = TimeSpan.FromSeconds(20);
if (args.Length == 2 && args[1] == "stack")
{
    await StackProbe.Run(args[0]);
    return;
}
if (args.Length is 2 or 3 && args[1].EndsWith(".etf", StringComparison.Ordinal))
{
    await EntryProbe.Compare(args[0],args[1],args.Length == 3 ? args[2] : "run");
    return;
}
bool detailed = args.Length > 1;
bool snapshots = args.Length == 2 && args[1] == "snapshot";
int[] sizes = [1,20,25,30,36,45,51,63,81,90,128,199,256,512,1000];
foreach (int size in snapshots ? sizes : new[] { 0 })
foreach (string op in snapshots ? new[] { "get","erase" } : new[] { "" })
foreach (string mode in detailed ? new[] { "on_heap" } : new[] { "on_heap", "off_heap" })
{
    await using var vm = new ProcessRuntime(4);
    var module = snapshots ? null : BeamModule.Prepare(File.ReadAllBytes(args[0]));
    if (snapshots)
    {
        using var prepared = vm.Modules.PrepareBeam(File.ReadAllBytes(args[0]),
            new BeamDependencySelection(["erlang"]));
        if (vm.Modules.PublishPreparedBeam(prepared).Status != BeamPublicationStatus.Published)
            throw new InvalidOperationException("snapshot_case");
    }
    Exception? failure = null;
    var actor = vm.Spawn(async c =>
    {
        var p = snapshots ? null : vm.Spawn(async ch =>
        {
            try
            {
                return await module!.Invoke(ch, "target", c.Self, A(mode));
            }
            catch (ErlangException ex) when (ex.Reason.Equals(A("normal")))
            {
                return A("ok");
            }
            catch (Exception ex)
            {
                failure = ex;
                vm.Send(c.Self, A("failed"));
                return A("failed");
            }
        });
        Pid? worker = null;
        try
        {
            var pid = p?.Pid ?? (Pid)await vm.Modules.Call(c, "snapshot_case", "start", c.Self);
            worker = pid;
            async Task Ack(string expected)
            {
                var response = await c.ReceiveAsync<Term>(v => v, timeout);
                if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
                if (!A(expected).Equals(response))
                    throw new InvalidOperationException($"{expected} vs {response}");
            }
            async Task Run(Term command)
            {
                vm.Send(pid, command);
                await Ack("done");
            }
            async Task Report(string label)
            {
                var keys = new[] { "memory", "total_heap_size", "heap_size", "message_queue_len", "trace", "memory" };
                var result = await Call(c, "process_info", pid, Cons.From(keys.Select(k => A(k))));
                var fields = Cons.Items(result).Cast<TupleTerm>().Select(x => ((Integer)x.Items[1]).Value).ToArray();
                if (!fields[0].Equals(fields[5]))
                    throw new InvalidOperationException("Memory changed inside a single request");
                Console.WriteLine($"{mode} {label} {fields[0]} {fields[1]} {fields[2]} {fields[3]} {fields[4]} {fields[0] - 8*fields[1]}");
            }
            await Ack("ready");
            if (detailed)
            {
                async Task Sample(int index)
                {
                    var fields = Cons.Items(await Call(c, "process_info", pid,
                        List(A("memory"),A("total_heap_size"),A("garbage_collection_info"),A("garbage_collection"))))
                        .Cast<TupleTerm>().Select(t => t.Items[1]).ToArray();
                    var stats = fields.Skip(2).SelectMany(Cons.Items).Cast<TupleTerm>()
                        .ToDictionary(t => ((Atom)t.Items[0]).Name, t => t.Items[1]);
                    var keys = new[] {"minor_gcs", "heap_block_size","heap_size","old_heap_block_size","old_heap_size","recent_size","stack_size"};
                    string prefix = snapshots ? $"{size} {op} " : "";
                    Console.WriteLine(prefix + $"{index} {fields[1]} {((Integer)fields[0]).Value-8*((Integer)fields[1]).Value} " +
                        string.Join(" ",keys.Select(key => ((Integer)stats[key]).Value)));
                }
                if (snapshots)
                {
                    await Sample(-1);
                    int stage = 0;
                    foreach (Term cmd in new Term[] { I(size), A(op), A("minor"), A("minor"), A("major") })
                    {
                        await Run(cmd);
                        await Sample(stage++);
                    }
                    vm.Send(pid, A("inspect"));
                    Term snapshot = await c.ReceiveAsync<Term>(v => v, timeout)
                        ?? throw new TimeoutException("Snapshot");
                    if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
                    var keys = new HashSet<int>();
                    foreach (var pair in Cons.Items(snapshot).Cast<TupleTerm>())
                    {
                        int key = checked((int)((Integer)pair.Items[0]).Value);
                        if (pair.Items.Count != 2 || !pair.Items[1].Equals(I(key)) ||
                            key < 1 || key > size || !keys.Add(key))
                            throw new InvalidOperationException("Invalid snapshot pair");
                    }
                    if (keys.Count != size)
                        throw new InvalidOperationException("Incomplete snapshot");
                    await Ack("done");
                    return A("ok");
                }
                await Run(A("collect"));
                await Sample(0);
                for(int i=1; i<=300;i++)
                {
                    await Run(I(-i));
                    await Sample(i);
                }
                await Run(A("replace"));
                await Sample(301);
                await Run(A("clear"));
                await Sample(302);
                await Run(A("collect"));
                await Sample(303);
                return A("ok");
            }
            await Report("initial");
            await Call(c, "link", pid);
            await Report("link");
            await Call(c, "unlink", pid);
            await Report("unlink");
            var monitor = await Call(c, "monitor", A("process"), pid);
            await Report("monitor");
            var next = await Call(c, "monitor", A("process"), pid, List(Tuple(A("alias"), A("demonitor"))));
            await Report("monitor2");
            await Call(c, "demonitor", monitor);
            await Call(c, "demonitor", next);
            await Report("demonitor");
            await Run(A("register"));
            var named = await Call(c, "monitor", A("process"), A("memory_probe"));
            await Report("named");
            await Call(c,"demonitor",named);
            await Run(A("unregister"));
            await Report("release");
            foreach (int length in new[] {8, 17, 0})
            {
                await Run(I(-1000-length));
                await Report("saved" + length);
            }
            await Run(A("collect"));
            await Report("collect");
            vm.Send(pid, I(42));
            await Report("small");
            vm.Send(pid, Tuple(A("a"),c.Self,A("b"),I(1)));
            await Report("tuple");
            vm.Send(pid, new BitString(new byte[120]));
            await Report("large_binary");
            vm.Send(pid, new BitString(new byte[23]));
            await Report("small_binary");
            vm.Send(pid, Cons.From(Enumerable.Range(1,40).Select(i => I(i))));
            await Report("list");
            await Run(A("collect"));
            await Report("collect_queued");
            await Run(A("drain"));
            await Report("empty");
            foreach (var n in new[] {1,7,8,9,10,12,18,33,64,80,128,256})
            {
                await Run(I(-n));
                await Report("put"+n);
            }
            await Run(A("replace"));
            await Report("replaced");
            await Run(A("clear"));
            await Report("erase_one");
            await Run(A("erase"));
            await Report("erase_all");
            await Run(A("collect"));
            await Report("cleared");
            foreach (string flag in new[] {"send","receive","call","arity","timestamp","monotonic_timestamp","strict_monotonic_timestamp"})
            {
                await Call(c,"trace",pid,A("true"),List(A(flag)));
                await Report(flag);
                await Call(c,"trace",pid,A("false"),List(A(flag)));
            }
            await Report("tracing_off");
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
        finally
        {
            if (worker is not null) vm.Send(worker, A("stop"));
            if (p is not null) await p.Completion.WaitAsync(timeout);
        }
        return Nil.Value;
    });
    await actor.Completion.WaitAsync(TimeSpan.FromSeconds(90));
    if (failure is not null)
        ExceptionDispatchInfo.Capture(failure).Throw();
}

static ValueTask<Term> Call(ProcessContext c,string f,params Term[] a)
    => c.Runtime.Modules.Call(c,"erlang",f,a);
