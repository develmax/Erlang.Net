using System.Text;
namespace Erlang.Tests;

internal static class DebugLoggerLivenessChecks
{
    internal static async Task Run()
    {
        await Explicit();
        await Named();
    }

    private static async Task Explicit()
    {
        await using var runtime = new ProcessRuntime();
        await DebugInternalAccess.Initialize(runtime);
        await using var logger = new RuntimeNodeFoundationHostActor(runtime);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        runtime.Register(DebugLoggerLivenessNames.Logger, logger.Process.Pid);
        await CheckExplicitRecipient(
            runtime,
            caller,
            logger,
            retiring: false
        );
        await CheckExplicitRecipient(
            runtime,
            caller,
            logger,
            retiring: true
        );
    }

    private static async Task CheckExplicitRecipient(
        ProcessRuntime runtime,
        RuntimeNodeFoundationHostActor caller,
        RuntimeNodeFoundationHostActor logger,
        bool retiring
    )
    {
        await using var victim = new RuntimeNodeFoundationHostActor(runtime);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var physicalReturn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool>? held = null;
        try
        {
            held = HoldNative(
                victim,
                DirtyNativeTestNames.Cpu,
                entered,
                release,
                physicalReturn,
                retiring ? null : (stopped, resume.Task)
            );
            DebugInternalAccess.Require(entered.Wait(DebugInternalTestNames.Deadline));

            if (retiring)
            {
                // This fresh owner reaches actual logical termination with its
                // dirty callback still blocked and host completion pending.
                await caller.Invoke(context =>
                {
                    runtime.Exit(context, victim.Process.Pid, Term.A(DebugLoggerLivenessNames.Kill));

                    return true;
                });
                DebugInternalAccess.Require(SpinWait.SpinUntil(
                    () => !runtime.IsAlive(victim.Process.Pid),
                    DebugInternalTestNames.Deadline
                ));
            }
            else
            {
                DebugLocksAccess.Cancel(await victim.Ready);
                await stopped.Task.WaitAsync(DebugInternalTestNames.Deadline);
            }

            DebugInternalAccess.Require(runtime.IsAlive(victim.Process.Pid) == !retiring
                && !victim.Process.Completion.IsCompleted && !physicalReturn.Task.IsCompleted);
            await Send(caller, victim.Process.Pid);
            await Receive(logger, caller.Process.Pid);
        }
        finally
        {
            release.Set();
            resume.TrySetResult();
            await SettleHeld(victim, held);
        }

        if (retiring)
        {
            Term reason = await victim.Process.Completion.WaitAsync(DebugInternalTestNames.Deadline);
            DebugInternalAccess.Require(reason.Equals(Term.A(DebugLoggerLivenessNames.Killed)));
        }
    }

    private static async Task Send(RuntimeNodeFoundationHostActor caller, Pid target)
    {
        await caller.InvokeAsync(async context =>
        {
            await context.Runtime.Modules.Call(
                context,
                DebugInternalTestNames.Runtime,
                DebugInternalTestNames.Flag,
                Term.A(DebugInternalTestNames.Logger),
                target
            );
            await DebugInternalAccess.Enabled(context, true);
            Term selected = await context.Runtime.Modules.Call(
                context,
                DebugInternalTestNames.Runtime,
                DebugLoggerLivenessNames.SystemInfo,
                Term.A(DebugInternalTestNames.Logger)
            );
            DebugInternalAccess.Require(selected.Equals(Term.A(DebugLoggerLivenessNames.Logger)));
            await DebugInternalAccess.Enabled(context, false);

            return true;
        });
    }

    private static Task<bool> Receive(RuntimeNodeFoundationHostActor logger, Pid sender) => logger.InvokeAsync(async context =>
    {
        Term? notice = await context.ReceiveAsync(message => message, DebugInternalTestNames.Deadline);
        DebugInternalAccess.Require(notice is TupleTerm { Items.Count: 5 } tuple && tuple.Items[0].Equals(Term.A(DebugInternalTestNames.Log)) && tuple.Items[4] is MapTerm { Entries.Count: 4 } metadata && metadata.Get(Term.A(DebugInternalTestNames.Pid)).Equals(sender));

        return true;
    });

    private static async Task Named()
    {
        using var output = new MemoryStream();
        using var error = new MemoryStream();
        using var streams = new RuntimeStandardStreams(output, error);
        await using var runtime = new ProcessRuntime(streams);
        await DebugInternalAccess.Initialize(runtime);
        await using var logger = new RuntimeNodeFoundationHostActor(runtime);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        runtime.Register(DebugLoggerLivenessNames.Logger, logger.Process.Pid);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var physicalReturn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool>? held = null;
        try
        {
            held = HoldNative(
                logger,
                DirtyNativeTestNames.Io,
                entered,
                release,
                physicalReturn,
                (stopped, resume.Task)
            );
            DebugInternalAccess.Require(entered.Wait(DebugInternalTestNames.Deadline));
            DebugLocksAccess.Cancel(await logger.Ready);
            await stopped.Task.WaitAsync(DebugInternalTestNames.Deadline);
            DebugInternalAccess.Require(runtime.IsAlive(logger.Process.Pid)
                && !logger.Process.Completion.IsCompleted && !physicalReturn.Task.IsCompleted);
            await caller.InvokeAsync(async context =>
            {
                await DebugInternalAccess.Enabled(context, true);
                await DebugInternalAccess.Enabled(context, false);

                return true;
            });
            DebugInternalAccess.Require(Encoding.UTF8.GetString(error.ToArray()).Contains(DebugLoggerLivenessNames.Prefix, StringComparison.Ordinal));
        }
        finally
        {
            release.Set();
            resume.TrySetResult();
            await SettleHeld(logger, held);
        }
    }

    private static Task<bool> HoldNative(
        RuntimeNodeFoundationHostActor actor,
        string kind,
        ManualResetEventSlim entered,
        ManualResetEventSlim release,
        TaskCompletionSource physicalReturn,
        (TaskCompletionSource Stopped, Task Resume)? keepRegistered
    ) => actor.InvokeAsync(async context =>
    {
        try
        {
            await DirtyNativeAccess.Schedule(
                context,
                kind,
                [],
                (_, _) =>
                {
                    entered.Set();
                    try
                    {
                        DebugInternalAccess.Require(release.Wait(DebugInternalTestNames.Deadline));

                        return Nil.Value;
                    }
                    finally
                    {
                        physicalReturn.TrySetResult();
                    }
                }
            );
        }
        catch (OperationCanceledException) when (keepRegistered is { } barrier && context.Cancellation.IsCancellationRequested)
        {
            // The cancellation interrupted the normal owner await, not the
            // physical callback. Keep this command inside the actor until the
            // logger observation finishes, before the canceled channel unwinds.
            barrier.Stopped.TrySetResult();
            await barrier.Resume.WaitAsync(DebugInternalTestNames.Deadline);

            throw;
        }

        return true;
    });

    private static async Task SettleHeld(RuntimeNodeFoundationHostActor actor, Task<bool>? held)
    {
        if (held is null) return;
        ProcessContext context = await actor.Ready;
        try
        {
            await held;
        }
        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
        {
            // The test explicitly canceled this owner while native work was held.
            // Its invocation may observe cancellation before the physical exit.
        }
        if (context.Cancellation.IsCancellationRequested)
            await actor.Process.Completion.WaitAsync(DebugInternalTestNames.Deadline);
    }
}
