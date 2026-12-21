using Erlang;
namespace Erlang.Tests;

internal static class InternalSystemCheckHostChecks
{
    internal static async Task StatusAndOwner()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var body = InternalSystemCheckHostAccess.Body(runtime);
        await actor.InvokeAsync(async context =>
        {
            bool bad = false;
            try
            {
                await body(context, [Term.I(17)]);
            }
            catch (ErlangException error)
            {
                bad = error.Reason.Equals(Term.A(InternalSystemCheckHostNames.BadArgument));
            }
            InternalSystemCheckHostAccess.Require(bad);
            bool held = false;
            try
            {
                await body(context, [Term.A(InternalSystemCheckHostNames.Schedulers)]);
            }
            catch (NotSupportedException)
            {
                held = true;
            }
            InternalSystemCheckHostAccess.Require(held);

            return true;
        });
        await using var foreign = new ProcessRuntime(1);
        await foreign.InitializeModulesAsync(_ => { });
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        await other.InvokeAsync(async context =>
{
    bool refused = false;
    try
    {
        await body(context, [Term.I(17)]);
    }
    catch (InvalidOperationException)
    {
        refused = true;
    }
    InternalSystemCheckHostAccess.Require(refused);

    return true;
});
    }

    internal static async Task ActualAcks()
    {
        await using var runtime = new ProcessRuntime(InternalSystemCheckHostNames.Participants);
        await InternalSystemCheckHostAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext context = await actor.Ready;
        var body = InternalSystemCheckHostAccess.Body(runtime);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        Task blocker = InternalSystemCheckHostAccess.BlockLane(runtime, entered, release);
        Task<Term>? running = null;
        try
        {
            await entered.Task.WaitAsync(InternalSystemCheckHostNames.Deadline);
            running = actor.InvokeAsync(async caller =>
{
    caller.Mailbox.Send(Term.A(InternalSystemCheckHostNames.Sentinel));

    return await body(caller, [Term.A(InternalSystemCheckHostNames.Schedulers)]);
});
            await InternalSystemCheckHostAccess.WaitForAck(context);
            InternalSystemCheckHostAccess.Require(!running.IsCompleted);
        }
        finally
        {
            release.Set();
            await blocker.WaitAsync(InternalSystemCheckHostNames.Deadline);
        }
        InternalSystemCheckHostAccess.Require((await running!.WaitAsync(InternalSystemCheckHostNames.Deadline)).Equals(Term.A(InternalSystemCheckHostNames.Ok)));
        await actor.InvokeAsync(async caller =>
        {
            Term? preserved = await caller.Mailbox.ReceiveAsync<Term>(term => term, InternalSystemCheckHostNames.Deadline, caller.Cancellation);
            InternalSystemCheckHostAccess.Require(preserved!.Equals(Term.A(InternalSystemCheckHostNames.Sentinel)) && caller.Mailbox.Count == 0);

            return true;
        });
    }

    internal static async Task CallerExitJoin()
    {
        await using var runtime = new ProcessRuntime(InternalSystemCheckHostNames.Participants);
        await InternalSystemCheckHostAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext context = await actor.Ready;
        var body = InternalSystemCheckHostAccess.Body(runtime);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        Task blocker = InternalSystemCheckHostAccess.BlockLane(runtime, entered, release);
        Task<Term>? running = null;
        try
        {
            await entered.Task.WaitAsync(InternalSystemCheckHostNames.Deadline);
            running = actor.InvokeAsync(async caller => await body(caller, [Term.A(InternalSystemCheckHostNames.Schedulers)]));
            await InternalSystemCheckHostAccess.WaitForAck(context);
            await controller.Invoke(caller =>
{
    runtime.Exit(caller, actor.Process.Pid, Term.A(InternalSystemCheckHostNames.Kill));

    return true;
});
            long started = Environment.TickCount64;
            while (!context.Cancellation.IsCancellationRequested && Environment.TickCount64 - started < InternalSystemCheckHostNames.Deadline.TotalMilliseconds) await Task.Delay(1);
            InternalSystemCheckHostAccess.Require(context.Cancellation.IsCancellationRequested && !running.IsCompleted);
        }
        finally
        {
            release.Set();
            await blocker.WaitAsync(InternalSystemCheckHostNames.Deadline);
        }
        bool cancelled = false;
        try
        {
            await running!.WaitAsync(InternalSystemCheckHostNames.Deadline);
        }
        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (ErlangException error) when (context.Cancellation.IsCancellationRequested && error.ExceptionClass == ErlangExceptionClasses.Exit && error.Reason.Equals(Term.A(InternalSystemCheckHostNames.Killed)))
        {
            cancelled = true;
        }
        InternalSystemCheckHostAccess.Require(cancelled);
        await actor.Process.Completion.WaitAsync(InternalSystemCheckHostNames.Deadline);
        InternalSystemCheckHostAccess.Require(!InternalSystemCheckHostAccess.Snapshot(context).Any(value => value is ReferenceTerm));
    }
}
