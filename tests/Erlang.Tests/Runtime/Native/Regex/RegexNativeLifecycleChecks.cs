namespace Erlang.Tests;

internal static class RegexNativeLifecycleChecks
{
    internal static async Task RealCancellation()
    {
        await using var runtime = new ProcessRuntime();
        var engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
        try
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var process = runtime.Spawn(async context =>
            {
                var pattern = RegexNativeAccess.Pattern(await RegexNativeAccess.Call(context, RegexNativeNames.Compile, RegexNativeNames.Bytes(RegexNativeNames.BacktrackPattern)));
                ready.TrySetResult();

                return await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Run,
                    RegexNativeNames.Bytes(new string('a', 500000) + RegexNativeNames.BacktrackSuffix),
                    pattern
                );
            });
            await ready.Task.WaitAsync(RegexNativeNames.Deadline);
            using var deadline = new CancellationTokenSource(RegexNativeNames.Deadline);
            while (engine.Report.Yields == 0 || engine.Report.Active == 0)
            {
                RegexNativeAccess.Require(!process.Completion.IsCompleted);
                await Task.Delay(1, deadline.Token);
            }
            RegexNativeAccess.Require(!process.Completion.IsCompleted);
            await using var killer = new RuntimeNodeFoundationHostActor(runtime);
            await killer.Invoke(context =>
 {
     RegexNativeAccess.Require(!process.Completion.IsCompleted && engine.Report.Active > 0);
     runtime.Exit(context, process.Pid, Term.A(RegexNativeNames.Kill));

     return true;
 });
            var reason = await process.Completion.WaitAsync(RegexNativeNames.Deadline);
            RegexNativeAccess.Require(reason.Equals(Term.A(RegexNativeNames.Killed)));
            var report = engine.Report;
            RegexNativeAccess.Require(report.Active == 0 && report.MatchDataCreated > 0 && report.MatchDataCreated == report.MatchDataFreed);
        }
        finally
        {
            await runtime.DisposeAsync();
        }
        RegexNativeAccess.Empty(engine);
    }

    internal static Task DisposeClose() => ClosePath(0);

    internal static Task HaltClose() => ClosePath(1);

    internal static Task InitializerClose() => ClosePath(2);

    private static async Task ClosePath(int mode)
    {
        await using var runtime = new ProcessRuntime();
        var engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
        Term? retained = null;
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            retained = RegexNativeAccess.Pattern(await RegexNativeAccess.Call(context, RegexNativeNames.Compile, RegexNativeNames.Bytes(RegexNativeNames.SingleValue)));

            return true;
        });
        if (mode == 0) await runtime.DisposeAsync();
        else if (mode == 1)
        {
            await runtime.RequestImmediateHalt(0);
            await runtime.HaltQuiescence.WaitAsync(RegexNativeNames.Deadline);
        }
        else
        {
            await actor.Invoke(context =>
 {
     runtime.Exit(context, runtime.InitializationPid, Term.A(RegexNativeNames.Kill));

     return true;
 });
            await runtime.DisposeAsync();
        }
        RegexNativeAccess.Empty(engine);
        GC.KeepAlive(retained);
    }
}
