using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var timeout = TimeSpan.FromSeconds(10);
foreach (string module in new[] { "erlang", "proc_lib" })
{
    var awake = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
    var wake = new FunctionTerm(0, async (ctx, _) =>
    {
        var c = (ProcessContext)ctx;
        var current = await runtime.Modules.Call(c, "erlang", "process_info", c.Self, Term.A("current_function"));
        if (current.Equals(Term.Tuple(Term.A("current_function"), Term.Tuple(Term.A("erlang"), Term.A("hibernate"), Term.I(3)))))
            throw new InvalidOperationException("Stale hibernate state");
        var location = await runtime.Modules.Call(c, "erlang", "process_info", c.Self, Term.A("current_location"));
        if (location.Equals(Term.Tuple(Term.A("current_location"), Term.Tuple(Term.A("erlang"), Term.A("hibernate"), Term.I(3), Nil.Value))))
            throw new InvalidOperationException("Stale hibernate location");
        var message = await c.ReceiveAsync(t => t, timeout);
        awake.SetResult(message ?? throw new TimeoutException());
        return Term.A("ok");
    });
    var child = runtime.Spawn(c => runtime.Modules.Call(c, module, "hibernate", Term.A("erlang"),
        Term.A("apply"), Term.List(wake, Nil.Value)));
    var observer = runtime.Spawn(async c =>
    {
        ValueTask<Term> Info(Term key) => runtime.Modules.Call(c, "erlang", "process_info", child.Pid, key);
        var waiting = Term.Tuple(Term.A("status"), Term.A("waiting"));
        while (!(await Info(Term.A("status"))).Equals(waiting))
        {
            if (child.Completion.IsCompleted) throw new InvalidOperationException("Early exit");
            await Task.Delay(1, c.Cancellation);
        }
        string[] keys = ["status","current_function","current_location","current_stacktrace","stack_size","message_queue_len"];
        var snapshot = await Info(Cons.From(keys.Select(key => Term.A(key))));
        var defaults = await runtime.Modules.Call(c, "erlang", "process_info", child.Pid);
        foreach (var key in keys)
        {
            var item = await Info(Term.A(key));
            if (!Cons.Items(snapshot).Contains(item) ||
                (key is not ("current_location" or "current_stacktrace") && !Cons.Items(defaults).Contains(item)))
                throw new InvalidOperationException($"Inconsistent {key} {snapshot} {defaults}");
        }
        Console.WriteLine($"{module} {snapshot}".Replace(", ", ","));
        runtime.Send(child.Pid, Term.A("go"));
        return Term.A("ok");
    });
    var reason = await observer.Completion.WaitAsync(timeout);
    if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException($"Observer {reason}");
    reason = await child.Completion.WaitAsync(timeout);
    if (!reason.Equals(Term.A("normal")) || !awake.Task.IsCompletedSuccessfully || !awake.Task.Result.Equals(Term.A("go")))
        throw new InvalidOperationException($"Wake failed {reason}");
}
