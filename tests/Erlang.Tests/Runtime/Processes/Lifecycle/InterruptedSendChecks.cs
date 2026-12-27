using static Erlang.Tests.ProcessLivenessTokenNames;

namespace Erlang.Tests;

internal static class InterruptedSendChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(2);
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        await using var sender = new RuntimeNodeFoundationHostActor(runtime);
        var target = await receiver.Ready.WaitAsync(Deadline);
        var actor = await sender.Ready.WaitAsync(Deadline);
        var watch = runtime.Monitor(target, actor.Self);
        var alias = runtime.CreateAlias(target, true, false);
        runtime.Register(RecipientName, target.Self);
        var payload = new BitString(new byte[PayloadBytes]);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> callback = sender.InvokeAsync(async context =>
        {
            ErlangOperatorValues.Send(context, target.Self, payload);
            sent.TrySetResult();

            // A host callback may resume after the process was removed. Exercise
            // both APIs without using the process token to cancel the wait.
            await resume.Task.WaitAsync(Deadline);
            foreach (var destination in new Term[] { target.Self, Term.A(RecipientName), alias })
            {
                try
                {
                    ErlangOperatorValues.Send(context, destination, payload);

                    return false;
                }
                catch (OperationCanceledException canceled) when (canceled.CancellationToken == context.Cancellation)
                {
                }
                try
                {
                    await ErlangOperatorValues.TrySendAsync(context, destination, payload);

                    return false;
                }
                catch (OperationCanceledException canceled) when (canceled.CancellationToken == context.Cancellation)
                {
                }
            }

            return true;
        });
        try
        {
            await sent.Task.WaitAsync(Deadline);
            runtime.Exit(target, actor.Self, Term.A(ProcessExitSignals.Kill));
            var down = Term.Tuple(
                Term.A(ProcessMessageTags.MonitorDown),
                watch,
                Term.A(ProcessMonitorKinds.Process),
                actor.Self,
                Term.A(ProcessExitReasons.Killed)
            );
            var result = await target.ReceiveAsync<Term>(t => t.Equals(down) ? t : null, Deadline);
            if (!down.Equals(result) || runtime.IsAlive(actor.Self) || !actor.Cancellation.IsCancellationRequested)
                throw new InvalidOperationException(UnexpectedExit);
        }
        finally
        {
            resume.TrySetResult();
        }
        if (!await callback.WaitAsync(Deadline))
            throw new InvalidOperationException(DeliveryAfterExit);
        if (!Term.A(ProcessExitReasons.Killed).Equals(await sender.Process.Completion.WaitAsync(Deadline)))
            throw new InvalidOperationException(UnexpectedExit);
        await runtime.Modules.Call(target, ProcessLivenessReferenceNames.Erlang, Collect);
        var first = await target.ReceiveAsync<Term>(t => t, Deadline);
        if (!payload.Equals(first) || target.Mailbox.Count != 0)
            throw new InvalidOperationException(DeliveryAfterExit);

        // A rejected send must not consume a reply alias. Host delivery still works.
        runtime.Send(alias, payload);
        var last = await target.ReceiveAsync<Term>(t => t, Deadline);
        if (!payload.Equals(last) || target.Mailbox.Count != 0 || runtime.Unalias(target, alias))
            throw new InvalidOperationException(ReplyAliasLost);
    }
}
