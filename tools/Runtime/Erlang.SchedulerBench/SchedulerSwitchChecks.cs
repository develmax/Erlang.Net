using Erlang;

internal static class SchedulerSwitchChecks
{
    private const SchedulerStrategy Compatible = SchedulerStrategy.CompatibleScheduler;
    private const SchedulerStrategy Optimized = SchedulerStrategy.OptimizedScheduler;
    private const SchedulerStrategy Deterministic = SchedulerStrategy.DeterministicScheduler;

    internal static async Task Run(int lanes)
    {
        await using var runtime = new ProcessRuntime(lanes);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = new[] { Optimized, Deterministic, Compatible, Deterministic, Optimized, Compatible };
        var replies = steps.Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        var actor = runtime.Spawn(async context =>
        {
            var original = context.Self;
            runtime.Send(original, Term.I(-1));
            ready.SetResult();
            for (int index = 0; index < steps.Length; index++)
            {
                var next = Term.I(index);
                await context.ReceiveAsync<Term>(t => t.Equals(next) ? t : null);
                Require(original.Equals(context.Self) && runtime.Scheduler == steps[index]);
                Require(runtime.OnlineSchedulerCount == (steps[index] == Deterministic ? 1 : lanes));
                replies[index].SetResult();
            }
            Require(Term.I(-1).Equals(await context.ReceiveAsync<Term>(t => t)));
            await runtime.SwitchSchedulerAsync(Deterministic, 17);
            Require(runtime.Scheduler == Deterministic);
            await runtime.SwitchSchedulerAsync(Compatible);

            return Nil.Value;
        });
        await ready.Task;
        for (int index = 0; index < steps.Length; index++)
        {
            await runtime.SwitchSchedulerAsync(steps[index], 17);
            runtime.Send(actor.Pid, Term.I(index));
            await replies[index].Task;
        }
        await Normal(actor);

        // Keep real work runnable while the host sends concurrent requests.
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int finished = 0;
        var workers = Enumerable.Range(0, 8).Select(_ => runtime.Spawn(async context =>
        {
            started.TrySetResult();
            for (int i = 0; i < 30000; i++)
                await context.ReduceAsync();
            Interlocked.Increment(ref finished);

            return Nil.Value;
        })).ToArray();
        await started.Task;
        await Task.WhenAll(Enumerable.Range(0, 48).Select(i => runtime.SwitchSchedulerAsync(steps[i % steps.Length])));
        await Task.WhenAll(workers.Select(Normal));
        Require(finished == workers.Length);
        await runtime.SwitchSchedulerAsync(Compatible);

        await Cancellation(runtime, delayCallback: false);
        await Cancellation(runtime, delayCallback: true);
        if (lanes > 1)
            await Binding(runtime, lanes);
        await using var single = new ProcessRuntime(lanes, new ProcessRuntimeOptions { Scheduler = Deterministic });
        await single.SwitchSchedulerAsync(Optimized);
        Require(single.OnlineSchedulerCount == lanes);
    }

    private static async Task Cancellation(ProcessRuntime runtime, bool delayCallback)
    {
        using var release = new ManualResetEventSlim();
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = runtime.Spawn(_ =>
        {
            running.SetResult();
            Require(release.Wait(TimeSpan.FromSeconds(10)));

            return ValueTask.FromResult<Term>(Nil.Value);
        });
        try
        {
            await running.Task;
            using var source = new CancellationTokenSource();
            var pending = runtime.SwitchSchedulerAsync(Deterministic, cancellationToken: source.Token);
            Require(!pending.IsCompleted);
            int online = runtime.OnlineSchedulerCount;
            if (delayCallback)
            {
                // Cancellation callbacks run newest first. Keep the dispatcher's
                // callback pending until the last turn ends and a new one runs.
                var probe = runtime.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
                using var delay = source.Token.Register(() =>
                {
                    release.Set();
                    Require(probe.Completion.Wait(TimeSpan.FromSeconds(10)));
                });
                source.Cancel();
                await Normal(probe);
            }
            else
            {
                source.Cancel();
            }
            try
            {
                await pending;
                throw new InvalidOperationException("A canceled scheduler switch committed.");
            }
            catch (OperationCanceledException error)
            {
                Require(error.CancellationToken == source.Token);
                Require(runtime.Scheduler == Compatible && runtime.OnlineSchedulerCount == online);
            }
        }
        finally
        {
            release.Set();
        }
        await Normal(blocked);
    }

    private static async Task Binding(ProcessRuntime runtime, int lanes)
    {
        var actor = runtime.Spawn(async context =>
        {
            await runtime.Modules.Call(
                context,
                "erlang",
                "process_flag",
                Term.A("scheduler"),
                Term.I(2)
            );
            bool rejected = false;
            try
            {
                await runtime.SwitchSchedulerAsync(Deterministic);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Require(rejected && runtime.Scheduler == Compatible && runtime.OnlineSchedulerCount == lanes);
            await runtime.Modules.Call(
                context,
                "erlang",
                "process_flag",
                Term.A("scheduler"),
                Term.I(0)
            );
            await runtime.Modules.Call(
                context,
                "erlang",
                "system_flag",
                Term.A("schedulers_online"),
                Term.I(lanes - 1)
            );
            await runtime.SwitchSchedulerAsync(Deterministic);
            await runtime.SwitchSchedulerAsync(Compatible);
            Require(runtime.OnlineSchedulerCount == lanes - 1);

            return Nil.Value;
        });
        await Normal(actor);
    }

    private static async Task Normal(ProcessHandle actor)
        => Require(Term.A("normal").Equals(await actor.Completion));

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("Live scheduler transition check failed.");
    }
}
