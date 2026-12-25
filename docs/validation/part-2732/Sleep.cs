using Erlang;
using Erlang.Otp;

foreach (string module in new[] { "erlang", "proc_lib" })
foreach (int count in new[] { 1, 120, 180, 183 })
foreach (int minimum in new[] { 233, 610 })
{
    await using var runtime = new ProcessRuntime(2);
    OtpModules.Register(runtime.Modules);
    var timeout = TimeSpan.FromSeconds(10);
    var awake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Term retained = Nil.Value;
    var value = Term.Tuple(Term.A("tag"), Cons.From(Enumerable.Range(1,count).Select(i => (Term)Term.I(i))));
    runtime.Modules.Register("probe", "wake", 1, async (ctx, values) =>
    {
        if (!value.Equals(values[0])) throw new InvalidOperationException("Wake value changed");
        var child = (ProcessContext)ctx;
        if (!(await child.ReceiveAsync(t => t, timeout))!.Equals(Term.A("go"))) throw new Exception();
        awake.SetResult();
        if (!(await child.ReceiveAsync(t => t, timeout))!.Equals(Term.A("stop"))) throw new Exception();
        retained = values[0];
        return Term.A("ok");
    });
    var observer = runtime.Spawn(async c =>
    {
        var pair = (TupleTerm)await runtime.Modules.Call(c, "erlang", "spawn_opt", Term.A(module), Term.A("hibernate"),
            Term.List(Term.A("probe"), Term.A("wake"), Term.List(value)),
            Term.List(Term.A("monitor"), Term.Tuple(Term.A("min_heap_size"), Term.I(minimum))));
        var pid = (Pid)pair.Items[0];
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
        Console.WriteLine($"{module} {count} {minimum} {sleep} {heap}".Replace(", ", ","));
        runtime.Send(pid, Term.A("stop"));
        _ = await c.ReceiveAsync(t => t is TupleTerm { Items.Count: 5 } down &&
            down.Items[0].Equals(Term.A("DOWN")) && down.Items[1].Equals(pair.Items[1]) &&
            down.Items[3].Equals(pid) && down.Items[4].Equals(Term.A("normal")) ? down : null, timeout)
            ?? throw new TimeoutException();
        if (!value.Equals(retained)) throw new InvalidOperationException("Wake argument expired after DOWN");
        return Term.A("ok");
    });
    var reason = await observer.Completion.WaitAsync(timeout);
    if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException($"Observer {reason}");
}
