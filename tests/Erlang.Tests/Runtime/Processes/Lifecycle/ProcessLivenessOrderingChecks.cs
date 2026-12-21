namespace Erlang.Tests;

internal static class ProcessLivenessOrderingChecks
{
    internal static async Task Run()
    {
        await Run(ProcessLivenessReferenceNames.Kill, false);
        await Run(ProcessLivenessReferenceNames.Normal, false);
        await Run(ProcessLivenessReferenceNames.Normal, true);
    }

    private static async Task Run(string reason, bool cancel)
    {
        await using var runtime = new ProcessRuntime(2);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext child = await target.Ready;
        await caller.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            ProcessLivenessReferenceNames.Erlang,
            ProcessLivenessReferenceNames.ProcessFlag,
            Term.A(ProcessLivenessReferenceNames.Scheduler),
            Term.I(1)
        ));
        await target.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            ProcessLivenessReferenceNames.Erlang,
            ProcessLivenessReferenceNames.ProcessFlag,
            Term.A(ProcessLivenessReferenceNames.Scheduler),
            Term.I(2)
        ));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> held = target.InvokeAsync(async context =>
        {
            entered.Set();
            if (!release.Wait(ProcessLivenessReferenceNames.Deadline))
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            await ReceiveForOrdering(runtime, context, context.Cancellation);

            return true;
        });
        Task<Term>? query = null;
        try
        {
            if (!entered.Wait(ProcessLivenessReferenceNames.Deadline))
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            query = caller.InvokeAsync(async context =>
            {
                await runtime.Modules.Call(
                    context,
                    ProcessLivenessReferenceNames.Erlang,
                    ProcessLivenessReferenceNames.Exit,
                    child.Self,
                    Term.A(reason)
                );
                ValueTask<Term> result = runtime.Modules.Call(
                    context,
                    ProcessLivenessReferenceNames.Erlang,
                    ProcessLivenessReferenceNames.Alive,
                    child.Self
                );
                sent.TrySetResult();

                return await result;
            });
            await sent.Task.WaitAsync(ProcessLivenessReferenceNames.Deadline);
            await Task.WhenAny(query, Task.Delay(ProcessLivenessReferenceNames.PendingWindow));
            if (cancel)
            {
                if (query.IsCompleted)
                    throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
                runtime.Exit(child, caller.Process.Pid, Term.A(ProcessLivenessReferenceNames.Kill));
                bool canceled = false;
                try
                {
                    await query.WaitAsync(ProcessLivenessReferenceNames.Deadline);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                if (!canceled || !(await caller.Process.Completion.WaitAsync(ProcessLivenessReferenceNames.Deadline)).Equals(Term.A(ProcessLivenessReferenceNames.Killed)))
                    throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            }
            release.Set();
            if (!cancel)
            {
                Term result = await query.WaitAsync(ProcessLivenessReferenceNames.Deadline);
                if (!result.Equals(Term.A(reason == ProcessLivenessReferenceNames.Kill ? ErlangBooleanAtoms.False : ErlangBooleanAtoms.True)))
                    throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            }
            if (reason != ProcessLivenessReferenceNames.Kill)
                runtime.Exit(child, child.Self, Term.A(ProcessLivenessReferenceNames.Kill));
            if (!(await target.Process.Completion.WaitAsync(ProcessLivenessReferenceNames.Deadline)).Equals(Term.A(ProcessLivenessReferenceNames.Killed)))
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
        }
        finally
        {
            release.Set();
            await held;
            if (query is not null && !cancel)
                await query.WaitAsync(ProcessLivenessReferenceNames.Deadline);
        }
    }

    internal static async Task ReceiveForOrdering(
        ProcessRuntime runtime,
        ProcessContext context,
        CancellationToken cancellation,
        Action<bool>? observe = null
    )
    {
        try
        {
            await context.Mailbox.ReceiveAsync<Term>(_ => null, TimeSpan.Zero, cancellation);
        }
        catch (OperationCanceledException) when (TerminalCancellation(runtime, context, observe)) { }
    }

    private static bool TerminalCancellation(ProcessRuntime runtime, ProcessContext context, Action<bool>? observe)
    {
        bool requested = context.Cancellation.IsCancellationRequested;
        observe?.Invoke(requested);

        return requested || !runtime.IsAlive(context.Self);
    }
}
