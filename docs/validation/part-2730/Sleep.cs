using Erlang;
using Erlang.Otp;

foreach (string module in new[] { "erlang", "proc_lib" })
foreach (int minimum in new[] { 233, 610 })
{
    await using var runtime = new ProcessRuntime(2);
    OtpModules.Register(runtime.Modules);
    var timeout = TimeSpan.FromSeconds(10);
    var awake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    runtime.Modules.Register("probe", "wake", 0, async (ctx, _) =>
    {
        var child = (ProcessContext)ctx;
        if (!(await child.ReceiveAsync(t => t, timeout))!.Equals(Term.A("go"))) throw new Exception();
        awake.SetResult();
        if (!(await child.ReceiveAsync(t => t, timeout))!.Equals(Term.A("stop"))) throw new Exception();
        done.SetResult();
        return Term.A("ok");
    });
    var observer = runtime.Spawn(async c =>
    {
        var pid = (Pid)await runtime.Modules.Call(c, "erlang", "spawn_opt", Term.A(module), Term.A("hibernate"),
            Term.List(Term.A("probe"), Term.A("wake"), Nil.Value),
            Term.List(Term.Tuple(Term.A("min_heap_size"), Term.I(minimum))));
        ValueTask<Term> Info(Term key) => runtime.Modules.Call(c, "erlang", "process_info", pid, key);
        async Task Wait()
        {
            while (!(await Info(Term.A("status"))).Equals(Term.Tuple(Term.A("status"), Term.A("waiting"))))
                await Task.Delay(1, c.Cancellation);
        }
        await Wait();
        var sleep = await Info(Term.List(Term.A("heap_size"), Term.A("total_heap_size"), Term.A("stack_size")));
        runtime.Send(pid, Term.A("go"));
        await awake.Task.WaitAsync(timeout);
        await Wait();
        var heap = await Info(Term.A("heap_size"));
        Console.WriteLine($"{module} {minimum} {sleep} {heap}".Replace(", ", ","));
        runtime.Send(pid, Term.A("stop"));
        await done.Task.WaitAsync(timeout);
        return Term.A("ok");
    });
    var reason = await observer.Completion.WaitAsync(timeout);
    if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException($"Observer {reason}");
}

// After the first wake there is a real 233-word heap to reclaim. A repeated
// transfer must neither accumulate empty slabs nor lose dictionary entries.
await using (var runtime = new ProcessRuntime(2))
{
    OtpModules.Register(runtime.Modules);
    var timeout = TimeSpan.FromSeconds(15);
    var key = Term.A("kept");
    var value = Term.Tuple(Term.A("value"), Term.List(Term.I(17), Term.I(23)));
    int count = 0;
    ValueTask<Term> Sleep(ProcessContext c) => runtime.Modules.Call(c, "erlang", "hibernate",
        Term.A("loop"), Term.A("resume"), Nil.Value);
    runtime.Modules.Register("loop", "resume", 0, async (ctx, _) =>
    {
        var c = (ProcessContext)ctx;
        if (!(await c.ReceiveAsync(t => t, timeout))!.Equals(Term.A("go"))) throw new Exception();
        if (!(await runtime.Modules.Call(c, "erlang", "get", key)).Equals(value))
            throw new InvalidOperationException("Lost dictionary value");
        if (Interlocked.Increment(ref count) == 32) return Term.A("ok");
        return await Sleep(c);
    });
    var child = runtime.Spawn(async c =>
    {
        await runtime.Modules.Call(c, "erlang", "put", key, value);
        return await Sleep(c);
    });
    var observer = runtime.Spawn(async c =>
    {
        ValueTask<Term> Info(string name) => runtime.Modules.Call(c, "erlang", "process_info", child.Pid, Term.A(name));
        Term? baseline = null;
        for (int i = 0; i < 32; i++)
        {
            while (Volatile.Read(ref count) != i ||
                !(await Info("status")).Equals(Term.Tuple(Term.A("status"), Term.A("waiting"))))
            {
                if (child.Completion.IsCompleted) throw new InvalidOperationException("Early exit");
                await Task.Delay(1, c.Cancellation);
            }
            var heap = await Info("heap_size");
            baseline ??= heap;
            if (!heap.Equals(baseline)) throw new InvalidOperationException($"Heap changed {baseline} {heap}");
            runtime.Send(child.Pid, Term.A("go"));
        }
        return Term.A("ok");
    });
    foreach (var actor in new[] { observer, child })
    {
        var reason = await actor.Completion.WaitAsync(timeout);
        if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException($"Loop {reason}");
    }
}
